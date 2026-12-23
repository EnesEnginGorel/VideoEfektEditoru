using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G79: ◇ tek tıkla bütün anlamlı ayarlara anahtar (seçim parametresi hariç, maske dahil, görüntü aynı, tek geri al), CapCut akışı,
    /// "Eğri" düğmesi (G42Click = gerçek fare), Ctrl+D "sona kadar" / sonda biten efekt.
    /// </summary>
    internal static partial class Program
    {
        /// <summary>Bir efektin tanımını "silinmiş gibi" gösterebilen kaynak (tanımı çözülemeyen efekt senaryosu).</summary>
        private sealed class G79Forgetful : IEffectSource
        {
            private readonly IEffectSource _inner;
            public string Forget;
            public G79Forgetful(IEffectSource inner) { _inner = inner; }
            public EffectDescriptor Resolve(string effectRef) { return effectRef == Forget ? null : _inner.Resolve(effectRef); }
            public IReadOnlyList<string> Codes { get { return _inner.Codes; } }
        }

        private static void RunG79Tests(Media unused)
        {
            Section("G79) ◇ bütün ayarları anahtarlar, \"Eğri\" düğmesi, Ctrl+D sona kadar efekt");
            Media video = MakeMedia("g79", "testsrc2=size=640x360:rate=30:duration=8", false);
            TestEditorForm form = G79NewForm(video, Effects);
            G79NewEffect(form);
            G79ChoiceAndInt(form);
            G79Masks(form);
            G79Disabled(form);
            G79Curve(form);
            G79Duplicate(form);
            form.Close();
            Application.DoEvents();
            form.Dispose();
            G79UnknownEffect(video);
        }

        private static TestEditorForm G79NewForm(Media video, IEffectSource effects)
        {
            var form = new TestEditorForm(effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(video.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);
            form.Transport.CloseVolumePopup();
            return form;
        }

        // ---------------------------------------------------------------- yardımcılar

        /// <summary>Öğede tMs anında anahtarı olan yollar (ordinal sıralı, virgülle).</summary>
        private static string G79PathsAt(EditorSession s, string id, long tMs)
        {
            IAnimatable o = s.Document.FindAnimatable(id);
            return o == null ? "" : string.Join(",", o.Animations.Where(k => k.Value.Any(x => x.TMs == tMs)).Select(k => k.Key).OrderBy(k => k, StringComparer.Ordinal));
        }

        private static string G79Sorted(IEnumerable<string> paths) { return string.Join(",", paths.OrderBy(p => p, StringComparer.Ordinal)); }

        private static double G79KeyValue(EditorSession s, string id, string path, long tMs)
        {
            Keyframe k = s.Document.FindAnimatable(id).Animations[path].First(x => x.TMs == tMs);
            return k.V;
        }

        private static void G79Seek(EditorForm form, int frame)
        {
            G70Seek(form, frame);
            Pump(() => false, 150);   // ◇ / Eğri düğmelerinin zamanlayıcısı
        }

        private static void G79Set(EditorForm form, string id, string path, long tMs, double v, string ease = null)
        {
            var args = new JObject { ["id"] = id, ["path"] = path, ["tMs"] = tMs, ["v"] = v };
            if (ease != null) args["ease"] = ease;
            CommandResult r = form.Session.Execute("setKeyframe", args);
            if (!r.Ok) throw new InvalidOperationException(string.Join("; ", r.Errors));
            Application.DoEvents();
        }

        private static void G79Run(EditorForm form, string command, JObject args)
        {
            CommandResult r = form.Session.Execute(command, args);
            if (!r.Ok) throw new InvalidOperationException(command + ": " + string.Join("; ", r.Errors));
            Application.DoEvents();
        }

        private static JObject G79Mask()
        {
            return new JObject { ["shape"] = "ellipse", ["x"] = 0.5, ["y"] = 0.5, ["w"] = 0.6, ["h"] = 0.5, ["feather"] = 0.05, ["invert"] = false };
        }

        private static void G79Select(EditorForm form, params string[] ids)
        {
            typeof(TimelineView).GetMethod("SetSelection", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form.Timeline, new object[] { ids.ToList() });
            Pump(() => false, 150);
        }

        // ---------------------------------------------------------------- A: yeni efekt (kenar durum 1-5)

        private static void G79NewEffect(EditorForm form)
        {
            Section("G79-A) Yeni eklenen shake: ◇ (gerçek tık) → bütün sayı ayarları; görüntü aynı; tek geri al; ikinci ◇ kaldırır; CapCut akışı");
            EditorSession s = form.Session;
            string fx = G70Add(form, "shake");
            G70Select(form, fx);
            G79Seek(form, 30);   // 1000 ms
            EffectItem before = s.Document.FindItem(fx);
            var expectedValues = new[] { "intensity", "mix", "params.amplitude", "params.frequency" }.ToDictionary(p => p, p => Animatable.ValueAt(before, p, 1000));
            byte[] picture = G70RenderBytes(s.Snapshot(), 1000, "g79_once");
            string json = s.Document.ToJson();
            int h = s.HistoryPosition;

            Pump(() => form.KeyframeButton.Enabled, 2000);
            G42Click(form.KeyframeButton);
            string paths = G79PathsAt(s, fx, 1000);
            Check("★1 yeni shake: ◇ → intensity, mix, genlik, frekans anahtarlandı (" + paths + ")", paths == "intensity,mix,params.amplitude,params.frequency");
            Check("durum satırı sayılı ve ilk anahtarda akışı anlatır (" + form.StatusText + ")",
                form.StatusText.Contains("4 ayar için keyframe eklendi") && form.StatusText.Contains("görüntü değişmedi") && form.StatusText.Contains("kendiliğinden eklenir"));
            Check("★2 her anahtarın değeri o anki değer", expectedValues.All(p => Math.Abs(G79KeyValue(s, fx, p.Key, 1000) - p.Value) < 1e-9));
            Check("★2 1000 ms karesi ◇'dan sonra bayt bayt aynı", picture.SequenceEqual(G70RenderBytes(s.Snapshot(), 1000, "g79_sonra")));
            Check("bilerek-boz: genliği değiştirince aynı kare FARKLI olur (karşılaştırma kör değil)",
                !picture.SequenceEqual(G70RenderBytes(G70Variant(s, G70Cmd("setKeyframe", new JObject { ["id"] = fx, ["path"] = "params.amplitude", ["tMs"] = 1000, ["v"] = 60 })), 1000, "g79_boz")));
            Check("◇ TEK geri al adımı", s.HistoryPosition == h + 1, (s.HistoryPosition - h).ToString());
            G70Undo(form);
            Check("★3 Ctrl+Z: belge ◇'dan önceki JSON ile AYNI", s.Document.ToJson() == json);
            Pump(() => false, 500);
            Check("Ctrl+Z (efektin son anahtarı gitti) kafayı yerinde bırakır (1000 ms; " + form.Transport.PlayheadMs + ")", form.Transport.PlayheadMs == 1000);
            G70Redo(form);

            Pump(() => form.KeyframeButton.Checked, 2000);
            h = s.HistoryPosition;
            G42Click(form.KeyframeButton);
            Check("★4 ikinci ◇ aynı anda BÜTÜN anahtarları kaldırdı (tek adım)", G79PathsAt(s, fx, 1000) == "" && s.HistoryPosition == h + 1, G79PathsAt(s, fx, 1000));
            Pump(() => false, 500);
            Check("★4 ikinci ◇'dan sonra kafa yerinde (1000 ms; " + form.Transport.PlayheadMs + ")", form.Transport.PlayheadMs == 1000);
            G70Undo(form);

            // ★5 CapCut akışı: ◇ (1000) → kafa 2000 → denetçide genliği değiştir → yalnız genlikte 2000 anahtarı
            G79Seek(form, 60);
            ItemInspector ii = form.Inspector;
            h = s.HistoryPosition;
            bool typed = G70Type(ii.ScrollHost, ii.ParamPanel.GetNumeric("amplitude"), 40);
            Check("★5 denetçide genlik 40 yazıldı (Otomatik keyframe KAPALI) → params.amplitude'da 2000 anahtarı = 40",
                typed && !form.Gizmo.AutoKeyframe && G79KeyValue(s, fx, "params.amplitude", 2000) == 40 && s.HistoryPosition == h + 1, G79PathsAt(s, fx, 2000));
            Check("★5 öteki yollarda 2000 anahtarı YOK", G79PathsAt(s, fx, 2000) == "params.amplitude", G79PathsAt(s, fx, 2000));
            Check("★5 1000'deki genlik anahtarı değişmedi", Math.Abs(G79KeyValue(s, fx, "params.amplitude", 1000) - expectedValues["params.amplitude"]) < 1e-9);
            G70Remove(form, fx);
        }

        // ---------------------------------------------------------------- A: @choice / @int / renk (kenar durum 1, 2, 8)

        private static void G79ChoiceAndInt(EditorForm form)
        {
            Section("G79-A) Seçim (@choice) parametresi anahtarlanmaz; tamsayı (@int) tamsayı kalır");
            EditorSession s = form.Session;
            string fx = G70Add(form, "lightleak");
            EffectDescriptor d = Effects.Resolve("lightleak");
            Check("kurulum: lightleak'te seçim (origin, motion), tamsayı (blobs) ve renk parametreleri var",
                d.Params.Count(p => p.Choices != null) == 2 && d.Params.Any(p => p.Name == "blobs" && p.IsInt) && d.Params.Any(p => p.Type == "color"));
            G79Set(form, fx, "params.strength", 0, 0.2);
            G79Set(form, fx, "params.strength", 2000, 1.2);
            G79Set(form, fx, "params.blobs", 0, 1);
            G79Set(form, fx, "params.blobs", 2000, 4);   // 1000 ms'de ara değer 2,5 → motor 2 gösterir
            G70Select(form, fx);
            G79Seek(form, 30);
            byte[] picture = G70RenderBytes(s.Snapshot(), 1000, "g79_int_once");
            Pump(() => form.KeyframeButton.Enabled, 2000);
            G42Click(form.KeyframeButton);
            string paths = G79PathsAt(s, fx, 1000);
            Check("★1 sayı ayarlarının hepsi anahtarlandı; origin, motion (seçim) ve renkler YOK (" + paths + ")",
                paths == "intensity,mix,params.blobs,params.dir,params.speed,params.strength,params.sx,params.sy");
            Check("@int: blobs anahtarı TAMSAYI (2,5 değil 2)", G79KeyValue(s, fx, "params.blobs", 1000) == 2, G79KeyValue(s, fx, "params.blobs", 1000).ToString());
            Check("★2 ara değerli strength'in anahtarı o anki değer (0,7)", Math.Abs(G79KeyValue(s, fx, "params.strength", 1000) - 0.7) < 1e-9);
            Check("★2 ara değerli öğede de kare bayt bayt aynı", picture.SequenceEqual(G70RenderBytes(s.Snapshot(), 1000, "g79_int_sonra")));
            Check("zaten anahtarlı öğede akış cümlesi TEKRAR EDİLMEZ (" + form.StatusText + ")",
                form.StatusText.Contains("ayar için keyframe eklendi") && !form.StatusText.Contains("kendiliğinden eklenir"));
            G70Remove(form, fx);
        }

        // ---------------------------------------------------------------- A: maske (kenar durum 6)

        private static void G79Masks(EditorForm form)
        {
            Section("G79-A) Maske: maskeli klip ve maskeli efekt; kırpma / ses / hız anahtarlanmaz");
            EditorSession s = form.Session;
            string clip = s.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            form.Timeline.SelectById(clip);
            G79Seek(form, 30);
            bool added = form.Timeline.ToggleKeyframeAtPlayhead();
            string plain = G79PathsAt(s, clip, 1000);
            Check("★6 maskesiz video klibi: yalnız 5 dönüşüm yolu (mask, kırpma, ses, hız yok) (" + plain + ")",
                added && plain == G79Sorted(new[] { "transform.x", "transform.y", "transform.scale", "transform.rotationDeg", "transform.opacity" }));
            G70Undo(form);

            G79Run(form, "setMask", new JObject { ["id"] = clip, ["mask"] = G79Mask() });
            form.Timeline.SelectById(clip);
            G79Seek(form, 30);
            form.Timeline.ToggleKeyframeAtPlayhead();
            string masked = G79PathsAt(s, clip, 1000);
            Check("★6 maskeli klip: 5 dönüşüm + 5 maske yolu (" + masked + ")",
                masked == G79Sorted(new[] { "mask.x", "mask.y", "mask.w", "mask.h", "mask.feather", "transform.x", "transform.y", "transform.scale", "transform.rotationDeg", "transform.opacity" }));
            G70Undo(form);
            G79Run(form, "setMask", new JObject { ["id"] = clip, ["mask"] = JValue.CreateNull() });

            string fx = G70Add(form, "shake");
            G79Run(form, "setMask", new JObject { ["id"] = fx, ["mask"] = G79Mask() });
            form.Timeline.SelectById(fx);
            G79Seek(form, 30);
            form.Timeline.ToggleKeyframeAtPlayhead();
            string efx = G79PathsAt(s, fx, 1000);
            Check("★6 maskeli efekt: ayarlar + 5 maske yolu (" + efx + ")",
                efx == G79Sorted(new[] { "intensity", "mix", "params.amplitude", "params.frequency", "mask.x", "mask.y", "mask.w", "mask.h", "mask.feather" }));
            G70Remove(form, fx);
        }

        // ---------------------------------------------------------------- A: kapalı durumlar (kenar durum 7)

        private static void G79Disabled(EditorForm form)
        {
            Section("G79-A) Kapalı durumlar korunur (bilerek-boz: belge değişmez)");
            EditorSession s = form.Session;
            string fx = G70Add(form, "shake");
            string late = G70Add(form, "flash", new JObject { ["startMs"] = 4000, ["durationMs"] = 500 });
            form.Timeline.SelectById(late);
            G79Seek(form, 30);
            string json = s.Document.ToJson();
            Check("bilerek-boz: kafa öğenin dışında → ◇ kapalı, belge aynı", !form.Timeline.ToggleKeyframeAtPlayhead() && s.Document.ToJson() == json && !form.KeyframeButton.Enabled);
            G79Select(form, fx, late);
            Check("bilerek-boz: çoklu seçim → ◇ kapalı, belge aynı", !form.Timeline.ToggleKeyframeAtPlayhead() && s.Document.ToJson() == json && !form.KeyframeButton.Enabled);
            string track = s.Document.EffectsTrack.Id;
            G79Run(form, "setTrack", new JObject { ["id"] = track, ["locked"] = true });
            form.Timeline.SelectById(fx);
            Pump(() => false, 200);
            json = s.Document.ToJson();
            Check("bilerek-boz: iz kilitli → ◇ kapalı, belge aynı (" + form.StatusText + ")",
                !form.Timeline.ToggleKeyframeAtPlayhead() && s.Document.ToJson() == json && !form.KeyframeButton.Enabled && form.StatusText.Contains("kilitli"));
            G79Run(form, "setTrack", new JObject { ["id"] = track, ["locked"] = false });
            G70Remove(form, fx);
            G70Remove(form, late);
        }

        // ---------------------------------------------------------------- C: "Eğri" düğmesi (kenar durum 10, 11)

        private static bool G79TipShown(EditorForm form) { return (bool)typeof(EditorForm).GetField("_curveTipShown", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form); }

        private static void G79Curve(EditorForm form)
        {
            Section("G79-C) \"Eğri\" düğmesi: kapalı/açık, gerçek tık → galeri → bounce, tek geri al, \"karışık\", dar şerit, ekran görüntüleri");
            EditorSession s = form.Session;
            var tip = (ToolTip)typeof(EditorForm).GetField("_toolTip", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            EditStripButton ease = form.EaseButton;
            string fx = G70Add(form, "shake");
            form.Timeline.ClearSelection();
            Pump(() => !ease.Enabled, 2000);
            Check("seçim yokken 'Eğri' soluk ve ipucu nedenini söyler (" + tip.GetToolTip(ease) + ")", !ease.Enabled && tip.GetToolTip(ease).Contains("seçin"));
            form.Timeline.SelectById(fx);
            G79Seek(form, 45);
            Check("★10 kafa anahtarda değilken 'Eğri' soluk, ipucu nedeni yazar", !ease.Enabled && tip.GetToolTip(ease).Contains("anahtarın üstünde değil"), tip.GetToolTip(ease));
            Control slot = form.Tools;
            MouseMsg(slot, 0x0200, 0, ease.Left + ease.Width / 2, ease.Top + ease.Height / 2);
            bool shown = G79TipShown(form);
            MouseMsg(slot, 0x0200, 0, 1, 1);
            Check("soluk düğmenin üstünde fare → neden ipucu olarak gösterilir, ayrılınca gizlenir", shown && !G79TipShown(form));

            G79Seek(form, 30);
            Pump(() => form.KeyframeButton.Enabled, 2000);
            G42Click(form.KeyframeButton);
            Pump(() => ease.Enabled, 2000);
            Check("anahtarın üstünde 'Eğri' açık, etiket 'Eğri', ipucu ortak eğriyi söyler (" + ease.Label + ")",
                ease.Enabled && ease.Label == "Eğri" && tip.GetToolTip(ease).Contains("linear"), tip.GetToolTip(ease));

            string json = s.Document.ToJson();
            G42Click(ease);
            Pump(() => form.Timeline.OpenCurvePopup != null, 2000);
            MyProject.UI.Controls.EasingPopup popup = form.Timeline.OpenCurvePopup;
            Check("★11 gerçek tık 'Eğri' → galeri açıldı, o andaki eğri işaretli (linear)", popup != null && popup.Gallery.Current == "linear", popup == null ? "galeri yok" : popup.Gallery.Current);
            if (popup != null) { popup.Close(); Pump(() => false, 200); }
            Check("bilerek-boz: galeriyi seçmeden kapatmak belgeyi değiştirmez", s.Document.ToJson() == json);

            int h = s.HistoryPosition;
            G42Click(ease);
            Pump(() => form.Timeline.OpenCurvePopup != null, 2000);
            popup = form.Timeline.OpenCurvePopup;
            if (popup != null) G71Gallery(popup, "bounce");
            Pump(() => false, 200);
            List<Keyframe> at = s.Document.FindItem(fx).Animations.Values.SelectMany(k => k).Where(k => k.TMs == 1000).ToList();
            Check("★10 galeriden 'bounce' → o andaki " + at.Count + " yolun hepsinde eğri bounce, TEK geri al adımı",
                at.Count == 4 && at.All(k => k.Ease == "bounce") && s.HistoryPosition == h + 1, string.Join(",", at.Select(k => k.Ease)) + " adım " + (s.HistoryPosition - h));
            Pump(() => tip.GetToolTip(ease).Contains("bounce"), 2000);
            Check("ipucu yeni eğriyi söyler", tip.GetToolTip(ease).Contains("bounce"), tip.GetToolTip(ease));

            G79Set(form, fx, "intensity", 1000, 1, "smooth");
            Pump(() => ease.Label == "Eğri: karışık", 2000);
            Check("eğriler farklıysa etiket 'Eğri: karışık'", ease.Label == "Eğri: karışık", ease.Label);
            G42Click(ease);
            Pump(() => form.Timeline.OpenCurvePopup != null, 2000);
            popup = form.Timeline.OpenCurvePopup;
            Check("karışıkken galeride hiçbir eğri işaretli değil", popup != null && popup.Gallery.IndexOf(popup.Gallery.Current) < 0, popup == null ? "galeri yok" : popup.Gallery.Current);
            if (popup != null) { popup.Close(); Pump(() => false, 200); }

            G79Narrow(form, "Eğri: karışık etiketiyle");
            G79Shots(form);
            G70Remove(form, fx);
        }

        /// <summary>1280 px: araç düğmeleri birbirine binmez, oynatma çubuğundan taşmaz, BEŞ eski düğmenin metni görünür.</summary>
        private static void G79Narrow(EditorForm form, string when)
        {
            form.ClientSize = new Size(1280, 800);
            Pump(() => false, 300);
            var row = new Control[] { form.SplitButton, form.DeleteButton, form.KeyframeButton,
                form.PrevKeyframeButton, form.NextKeyframeButton, form.EaseButton, form.DuplicateButton, form.MarkerButton };
            var rects = row.Select(c => c.RectangleToScreen(c.ClientRectangle)).ToList();
            string overlap = "";
            for (int a = 0; a < rects.Count; a++)
                for (int b = a + 1; b < rects.Count; b++)
                    if (rects[a].IntersectsWith(rects[b])) overlap += row[a].AccessibleName + "×" + row[b].AccessibleName + " ";
            Rectangle bar = form.Tools.RectangleToScreen(form.Tools.ClientRectangle);
            string outside = string.Join(" ", row.Where((c, i) => !bar.Contains(rects[i]) || !c.Visible).Select(c => c.AccessibleName));
            Check("1280 px (" + when + "): araç şeridi taşmıyor, düğmeler binmiyor (çakışan: " + (overlap == "" ? "yok" : overlap) + "; dışarıda: " + (outside == "" ? "yok" : outside) + ")", overlap == "" && outside == "");
            var tools = form.Tools.Controls.Cast<Control>().ToList();
            Check("1280 px: araç düğmelerinin hepsi araç yuvasının içinde (en sağ " + tools.Max(c => c.Right) + " ≤ yuva " + form.Tools.Width + ")", tools.Max(c => c.Right) <= form.Tools.Width);
            var five = new[] { form.SplitButton, form.DeleteButton, form.KeyframeButton, form.AddMediaButton, form.AddTextButton };
            Check("1280 px: Böl, Sil, Keyframe, Medya, Yazı metinleri hâlâ görünür (" + string.Join(", ", five.Select(b => "'" + b.Text + "'")) + "; yuva " + form.Tools.Width + ")",
                five.All(b => b.Text.Length > 0));
        }

        private static void G79Shots(EditorForm form)
        {
            G79Shot(form, "g79_dar_1280.png", new Size(1280, 800), MyProject.UI.ThemeKind.Dark);
            G79Shot(form, "g79_seridi_koyu.png", new Size(1600, 800), MyProject.UI.ThemeKind.Dark);
            G79Shot(form, "g79_seridi_acik.png", new Size(1600, 800), MyProject.UI.ThemeKind.Light);
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            form.ClientSize = new Size(1280, 800);
            Pump(() => false, 300);
        }

        private static void G79Shot(EditorForm form, string file, Size size, MyProject.UI.ThemeKind theme)
        {
            MyProject.UI.UiTheme.SetTheme(theme);
            form.ClientSize = size;
            Pump(() => false, 600);
            string png = Path.Combine(_dir, file);
            string how;
            try { how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents); }
            catch (System.ComponentModel.Win32Exception)
            {
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                    bmp.Save(png, ImageFormat.Png);
                }
                how = "DrawToBitmap";
            }
            Console.WriteLine("   PNG: " + png + " — " + how);
            Check("ekran görüntüsü " + file + " yazıldı (Eğri " + (form.EaseButton.Enabled ? "açık" : "KAPALI") + ")", File.Exists(png) && new FileInfo(png).Length > 5000 && form.EaseButton.Enabled);
        }

        // ---------------------------------------------------------------- D: Ctrl+D (E5)

        private static void G79Duplicate(EditorForm form)
        {
            Section("G79-D) Ctrl+D: sona kadar ve sonda biten efekt aynı başlangıçta, hemen üstündeki katmanda; ortada biten eski davranış");
            EditorSession s = form.Session;
            Func<List<EffectItem>> chain = () => s.Document.AllItems().ToList();   // G96: kopya, dolu yerin hemen üstündeki katmandadır (alttan üste sıra)
            foreach (EffectItem old in chain()) G70Remove(form, old.Id);
            G79Run(form, "addEffect", new JObject { ["effect"] = "vignette", ["startMs"] = 2000, ["untilEnd"] = true, ["seed"] = 7 });
            string whole = chain()[0].Id;

            form.Timeline.SelectById(whole);
            string json = s.Document.ToJson();
            int h = s.HistoryPosition;
            bool dup = form.Timeline.DuplicateSelection();
            Pump(() => false, 200);
            List<EffectItem> now = chain();
            Check("sona kadar efekt: Ctrl+D hata vermez; kopya AYNI başlangıçta (2000), hemen üstünde, yine sona kadar (" + form.StatusText + ")",
                dup && now.Count == 2 && now[0].Id == whole && now[1].StartMs == 2000 && now[1].UntilEnd && now[1].Seed == 7 && now[1].Envelope.TotalMs == 6000 && s.HistoryPosition == h + 1,
                string.Join(" ", now.Select(e => e.Id + "@" + e.StartMs + "+" + e.Envelope.TotalMs)));
            G70Undo(form);
            Check("Ctrl+Z tek adım: belge aynı", s.Document.ToJson() == json);

            string mid = G70Add(form, "flash", new JObject { ["startMs"] = 1000, ["durationMs"] = 500 });   // [whole, mid]
            json = s.Document.ToJson();
            foreach (string[] order in new[] { new[] { whole, mid }, new[] { mid, whole } })
            {
                G79Select(form, order);
                h = s.HistoryPosition;
                dup = form.Timeline.DuplicateSelection();
                Pump(() => false, 200);
                now = chain();
                EffectItem copyWhole = now.FirstOrDefault(e => e.Id != whole && e.Effect == "vignette"), copyMid = now.FirstOrDefault(e => e.Id != mid && e.Effect == "flash");
                Func<string, int> layer = id => s.Document.Tracks.FindIndex(t => t.Items.Any(e => e.Id == id));
                Check("çoklu seçim (" + string.Join("+", order) + "): sona kadar olan 2000'de, ortada biten 1500'de; kopyalar özgünlerinin üstünde ve hiçbir katmanda binme yok (" + form.StatusText + ")",
                    dup && now.Count == 4 && copyWhole != null && copyWhole.StartMs == 2000 && copyWhole.UntilEnd && copyMid != null && copyMid.StartMs == 1500
                    && layer(copyWhole.Id) == layer(whole) + 1 && layer(copyMid.Id) >= layer(mid)
                    && s.Document.Tracks.All(t => t.Items.All(a => t.Items.All(b => a == b || a.StartMs + a.Envelope.TotalMs <= b.StartMs || b.StartMs + b.Envelope.TotalMs <= a.StartMs))),
                    string.Join(" ", now.Select(e => e.Id + ":" + e.Effect + "@" + e.StartMs + " kat " + layer(e.Id))));
                Check("çoklu çoğaltma TEK geri al adımı", s.HistoryPosition == h + 1, (s.HistoryPosition - h).ToString());
                G70Undo(form);
                Check("Ctrl+Z: ilk haline döndü", s.Document.ToJson() == json);
            }

            string tail = G70Add(form, "flash", new JObject { ["startMs"] = 7000, ["durationMs"] = 1000 });   // tam sonda biter (8000)
            form.Timeline.SelectById(tail);
            dup = form.Timeline.DuplicateSelection();
            Pump(() => false, 200);
            now = chain();
            int at = now.FindIndex(e => e.Id == tail);
            EffectItem tailCopy = now.FirstOrDefault(e => e.Id != tail && e.StartMs == 7000);
            Check("tam sonda biten normal efekt: kopya AYNI başlangıçta (7000), sonraki sırada (" + form.StatusText + ")",
                dup && at >= 0 && tailCopy != null && now.IndexOf(tailCopy) > at && !tailCopy.UntilEnd && tailCopy.Envelope.TotalMs == 1000,
                string.Join(" ", now.Select(e => e.Id + "@" + e.StartMs)));
            CommandResult oldWay = s.Execute("addEffect", new JObject { ["effect"] = "flash", ["startMs"] = 8000, ["durationMs"] = 1000 });
            Check("bilerek-boz: eski yer (bitişi = 8000) motorca reddedilir", !oldWay.Ok, oldWay.Ok ? "kabul edildi" : "");
        }

        // ---------------------------------------------------------------- A: tanımı çözülemeyen efekt (kenar durum 9)

        private static void G79UnknownEffect(Media video)
        {
            Section("G79-A) Efektin tanımı bulunamıyor: hata yok, bütün sayı parametreleri, durum satırı söyler");
            var source = new G79Forgetful(Effects);
            TestEditorForm form = G79NewForm(video, source);
            EditorSession s = form.Session;
            string fx = G70Add(form, "lightleak");
            form.Timeline.SelectById(fx);
            G79Seek(form, 30);
            source.Forget = "lightleak";
            bool ok = form.Timeline.ToggleKeyframeAtPlayhead();
            string status = form.StatusText;
            source.Forget = null;
            string paths = G79PathsAt(s, fx, 1000);
            Check("★9 tanım yokken ◇ çalışır: sayı parametrelerinin HEPSİ (seçim olanlar dahil), renk yok (" + paths + ")",
                ok && paths == "intensity,mix,params.blobs,params.dir,params.motion,params.origin,params.speed,params.strength,params.sx,params.sy");
            Check("★9 durum satırı bunu söyler (" + status + ")", status.Contains("tanımı bulunamadı"));
            form.Close();
            Application.DoEvents();
            form.Dispose();
        }
    }
}
