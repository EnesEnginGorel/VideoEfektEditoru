using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EditorUiSandbox
{
    // G96: katmanlar arası sürükleme gerçek pencere iletileriyle (WM_LBUTTONDOWN/MOUSEMOVE/LBUTTONUP). İmleç oynatılmaz.
    internal static partial class Program
    {
        /// <summary>Test projesi: V1 (4 sn video) · E (efekt 1000–2000) · V2 (küçük görsel 0–3000) · T (yazı 500–1500) · A (iki ses klibi).</summary>
        private sealed class G96World : IDisposable
        {
            public TestEditorForm Form;
            public string V1, E, V2, T, A, Clip1, Fx, Clip2, Text, Audio1, Audio2;
            public EditorSession S { get { return Form.Session; } }
            public TimelineView Tl { get { return Form.Timeline; } }
            public ProjectDocument Doc { get { return Form.Session.Document; } }
            public string Json { get { return Form.Session.Document.ToJson().ToString(); } }
            public Rectangle Row(string track) { return Tl.GetTrackHeaderBounds(track); }
            public string TrackOf(string id) { return Doc.Tracks.First(t => t.Items.Any(x => x.Id == id) || t.Clips.Any(x => x.Id == id) || t.Texts.Any(x => x.Id == id)).Id; }
            public int IndexOf(string track) { return Doc.Tracks.FindIndex(t => t.Id == track); }
            /// <summary>Katman sırası kısa yazıyla, alttan üste: "video:cl_1 effects:fx_1 …".</summary>
            public string Layers()
            {
                return string.Join(" ", Doc.Tracks.Select(t => t.Kind + ":" + string.Join("+", t.Items.Select(x => x.Id).Concat(t.Clips.Select(x => x.Id)).Concat(t.Texts.Select(x => x.Id)))));
            }
            public void Dispose() { Form.Close(); Application.DoEvents(); Form.Dispose(); }
        }

        private static G96World G96New(Media video)
        {
            var w = new G96World { Form = G79NewForm(video, Effects) };
            w.Form.ClientSize = new Size(1280, 1000);
            w.Tl.Height = 560;
            string pic = Path.Combine(_dir, "g96_ust.png"), wav = Path.Combine(_dir, "g96_ses.wav");
            if (!File.Exists(pic))
                using (var bmp = new Bitmap(640, 360))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(40, 90, 160));
                    for (int i = 0; i < 640; i += 40) g.FillRectangle(Brushes.DarkOrange, i, 0, 20, 360);
                    bmp.Save(pic, ImageFormat.Png);
                }
            if (!File.Exists(wav)) Ffmpeg("-f lavfi -i \"sine=frequency=220:duration=1\" \"" + wav + "\"");
            EditorSession s = w.S;
            Func<string, JObject, string> run = (cmd, a) =>
            {
                CommandResult r = s.Execute(cmd, a);
                if (!r.Ok) throw new InvalidOperationException(cmd + ": " + string.Join("; ", r.Errors));
                return r.CreatedIds.Count > 0 ? r.CreatedIds[0] : null;
            };
            w.V1 = w.Doc.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Id;
            w.E = w.Doc.EffectsTrack.Id;
            w.Clip1 = w.Doc.FindTrack(w.V1).Clips[0].Id;
            w.V2 = run("addTrack", new JObject { ["kind"] = "video", ["index"] = 2 });
            w.T = run("addTrack", new JObject { ["kind"] = "text", ["index"] = 3 });
            w.A = run("addTrack", new JObject { ["kind"] = "audio" });
            string md = run("addMedia", new JObject { ["path"] = pic, ["kind"] = "image", ["width"] = 640, ["height"] = 360 });
            w.Clip2 = run("addClip", new JObject { ["media"] = md, ["startMs"] = 0, ["durationMs"] = 3000, ["track"] = w.V2 });
            run("setTransform", new JObject { ["id"] = w.Clip2, ["x"] = 0.75, ["y"] = 0.25, ["scale"] = 0.4 });
            w.Fx = run("addEffect", new JObject { ["effect"] = "flash", ["startMs"] = 1000, ["seed"] = 3, ["track"] = w.E, ["envelope"] = new JObject { ["attackMs"] = 10, ["holdMs"] = 900, ["decayMs"] = 90, ["curve"] = "linear" } });
            w.Text = run("addText", new JObject { ["text"] = "MERHABA", ["startMs"] = 500, ["durationMs"] = 1000, ["track"] = w.T });
            string au = run("addMedia", new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = 1000 });
            w.Audio1 = run("addClip", new JObject { ["media"] = au, ["startMs"] = 0, ["track"] = w.A });
            w.Audio2 = run("addClip", new JObject { ["media"] = au, ["startMs"] = 1500, ["track"] = w.A });
            w.Tl.ModifierOverride = Keys.None;
            w.Tl.PixelsPerSecond = 150;
            w.Tl.ScrollMs = 0;
            Pump(() => !w.Tl.StripsLoading, 10000);
            return w;
        }

        private static Point G96Mid(Rectangle r) { return new Point(r.X + r.Width / 2, r.Y + Math.Min(r.Height / 2, 14)); }

        /// <summary>Fareyi basar ve hedefe altı adımda götürür; BIRAKMAZ (ara durum incelenebilsin).</summary>
        private static void G96Press(TimelineView t, Point from, Point to)
        {
            MouseMsg(t, WM_MOUSEMOVE_, 0, from.X, from.Y);
            MouseMsg(t, WM_LBUTTONDOWN, MK_LBUTTON_, from.X, from.Y);
            for (int i = 1; i <= 6; i++) MouseMsg(t, WM_MOUSEMOVE_, MK_LBUTTON_, from.X + (to.X - from.X) * i / 6, from.Y + (to.Y - from.Y) * i / 6);
            Application.DoEvents();
        }

        private static void G96Release(TimelineView t, Point at)
        {
            MouseMsg(t, WM_LBUTTONUP, 0, at.X, at.Y);
            Pump(() => false, 30);
        }

        private static void G96Drag(TimelineView t, Point from, Point to) { G96Press(t, from, to); G96Release(t, to); }

        /// <summary>Öğeyi tutup y yüksekliğine (ve dx kadar yana) bırakır.</summary>
        private static void G96DragItem(G96World w, string id, int y, int dx = 0)
        {
            Point from = G96Mid(w.Tl.GetItemBounds(id));
            G96Drag(w.Tl, from, new Point(from.X + dx, y));
        }

        /// <summary>Tek Geri Al (Ctrl+Z) belgeyi bayt bayt eski hâline getirdi mi?</summary>
        private static void G96UndoIs(G96World w, string before, string what)
        {
            InvokeCmdKey(w.Form, Keys.Control | Keys.Z);
            Pump(() => false, 30);
            Check(what + ": TEK geri al eski belgeyi bayt bayt getirdi", w.Json == before);
        }

        private static SKColor G96Pixel(G96World w, string name)
        {
            using (SKBitmap b = G70Render(w.S.Snapshot(), 1500, "g96_" + name)) return b.GetPixel((int)(b.Width * 0.75), (int)(b.Height * 0.25));
        }

        private static void RunG96Tests(Media video)
        {
            using (G96World w = G96New(video))
            {
                G96EffectLayers(w);
                G96ClipLayers(w);
                G96TextAndAudio(w);
                G96Refusals(w);
                G96Multi(w);
                G96OneLayer(w);
                G96Reach(w);
                G96Adding(w);
                G96Copies(w);
                G96Headers(w);
                G96Keyboard(w);
                G96KeepMouse(w);
                G96KeepMenus(w);
            }
            G96EdgeScroll(video);
            G96FirstEffect(video);
        }

        /// <summary>İlk efekt nereye bırakılırsa bırakılsın boş "+ Efekt ekle" katmanı ortada kalmaz ve efekt videoyu etkiler.</summary>
        private static void G96FirstEffect(Media video)
        {
            Section("G96-H ilk efekt: boş efekt katmanı ortada kalmaz");
            using (var w = new G96World { Form = G79NewForm(video, Effects) })
            {
                w.Form.ClientSize = new Size(1280, 1000);
                w.Tl.Height = 560;
                Pump(() => false, 50);
                w.V1 = w.Doc.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Id;
                w.E = w.Doc.EffectsTrack.Id;
                string before = w.Json;
                Rectangle v = w.Row(w.V1), e = w.Row(w.E);
                int x = w.Tl.XAtMs(500);
                Check("başta boş katman daveti var", w.Tl.GetInviteBounds(w.E) != Rectangle.Empty);
                foreach (var place in new[]
                {
                    new { Name = "videonun üst kenarı", Y = v.Y + 2 }, new { Name = "videonun ortası", Y = v.Y + v.Height / 2 }, new { Name = "videonun alt kenarı", Y = v.Bottom - 2 },
                    new { Name = "efekt katmanının üst kenarı", Y = e.Y + 1 }, new { Name = "efekt katmanının ortası", Y = e.Y + e.Height / 2 }, new { Name = "efekt katmanının alt kenarı", Y = e.Bottom - 1 }
                })
                {
                    G96Drop(w, G96Card("shake"), new Point(x, place.Y));
                    Check(place.Name + ": tek efekt katmanı, videonun üstünde, davet yok (" + w.Layers() + ")",
                        w.Doc.Tracks.Count(t => t.Kind == ProjectDocument.EffectsKind) == 1 && w.Doc.FindTrack(w.E).Items.Count == 1 && w.IndexOf(w.E) > w.IndexOf(w.V1) && w.Tl.GetInviteBounds(w.E) == Rectangle.Empty);
                    G96UndoIs(w, before, place.Name);
                }

                // boş efekt katmanı videonun ALTINDA kalmışsa (klip en üste sürüklenince olur) çift tıkla eklenen efekt onu yukarı alır
                w.S.Execute("moveTrack", new JObject { ["id"] = w.E, ["index"] = 0 });
                string low = w.Json;
                w.Form.UseLibraryItem(new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = "shake", Title = "Sarsıntı" });
                Check("altta kalan boş katman yukarı alındı, ikinci katman açılmadı (" + w.Layers() + ")",
                    w.Doc.Tracks.Count(t => t.Kind == ProjectDocument.EffectsKind) == 1 && w.Doc.FindTrack(w.E).Items.Count == 1 && w.IndexOf(w.E) > w.IndexOf(w.V1));
                G96UndoIs(w, low, "çift tıkla ekleme");
            }
        }

        private static void G96EffectLayers(G96World w)
        {
            Section("G96-B efekt üst videonun üstüne ve altına");
            string before = w.Json;
            SKColor under = G96Pixel(w, "alt");
            Rectangle v2 = w.Row(w.V2);
            Point from = G96Mid(w.Tl.GetItemBounds(w.Fx)), to = new Point(from.X + 3, v2.Y + 4);
            G96Press(w.Tl, from, to);
            Check("sürüklerken belge değişmedi, mavi çizgi V2'nin üst kenarında, hayalet çizginin üstünde",
                w.Json == before && w.Tl.NewLayerLineY == v2.Y && w.Tl.GhostBounds.Count == 1 && w.Tl.GhostBounds[0].Top < v2.Y && w.Tl.GhostBounds[0].Bottom > v2.Y);
            G96Release(w.Tl, to);
            Check("efekt V2'nin üstünde yeni katmanda; boşalan iz kalktı (" + w.Layers() + ")", w.IndexOf(w.TrackOf(w.Fx)) == w.IndexOf(w.V2) + 1 && w.Doc.FindTrack(w.E) == null);
            Check("başlangıç anı kaymadı (elin 3 px yana kayması zaman sayılmaz)", w.Doc.FindItem(w.Fx).StartMs == 1000);
            SKColor over = G96Pixel(w, "ust");
            Check("ham kare: üst videonun pikseli DEĞİŞTİ (" + under + " → " + over + ")", over != under);
            Check("durum çubuğunda ad var, iç kimlik yok: " + w.Form.StatusFullText, w.Form.StatusFullText.Contains("Flaş") && !w.Form.StatusFullText.Contains("trk_") && !w.Form.StatusFullText.Contains("fx_"));

            string above = w.Json;
            G96DragItem(w, w.Fx, w.Row(w.V2).Bottom - 3);
            Check("efekt V2'nin altına döndü (" + w.Layers() + ")", w.IndexOf(w.TrackOf(w.Fx)) == w.IndexOf(w.V2) - 1);
            Check("ham kare: üst videonun pikseli yine efektsiz", G96Pixel(w, "geri") == under);
            G96UndoIs(w, above, "altına taşıma");
            G96UndoIs(w, before, "üstüne taşıma");

            // kendi satırı: yalnız zaman
            G96DragItem(w, w.Fx, G96Mid(w.Tl.GetItemBounds(w.Fx)).Y + 8, 75);
            Check("kendi satırında 8 px dikey kayma: katman aynı, yalnız zaman (" + w.Doc.FindItem(w.Fx).StartMs + ")", w.TrackOf(w.Fx) == w.E && Math.Abs(w.Doc.FindItem(w.Fx).StartMs - 1500) <= 40);
            G96UndoIs(w, before, "zaman kaydırma");

            // kendi katmanında dolu yer: en yakın boş yere oturur, katman açılmaz
            G79Run(w.Form, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 2500, ["seed"] = 1, ["track"] = w.E, ["envelope"] = new JObject { ["attackMs"] = 0, ["holdMs"] = 1000, ["decayMs"] = 0, ["curve"] = "linear" } });
            string two = w.Json;
            G96DragItem(w, w.Fx, G96Mid(w.Tl.GetItemBounds(w.Fx)).Y, 120);   // 1000 → ~1800; 2500'deki efekte binerdi
            EffectItem fx = w.Doc.FindItem(w.Fx);
            Check("efekt dolu yere bırakılınca en yakın boş yere oturdu (" + fx.StartMs + "), iz sayısı aynı", fx.StartMs == 1500 && w.TrackOf(w.Fx) == w.E && w.Form.StatusFullText.Contains("boş yere"));
            G96UndoIs(w, two, "boş yere oturma");
            w.S.Undo();
        }

        private static void G96ClipLayers(G96World w)
        {
            Section("G96-B klip");
            string before = w.Json;
            int count = w.Doc.Tracks.Count;
            Rectangle e = w.Row(w.E);
            G96DragItem(w, w.Clip2, e.Bottom - 2);
            Check("görsel efekt katmanının altına bırakıldı → araya yeni video katmanı (" + w.Layers() + ")",
                w.IndexOf(w.TrackOf(w.Clip2)) == w.IndexOf(w.E) - 1 && w.TrackOf(w.Clip2) != w.V1 && w.Doc.Tracks.Count == count);
            G96UndoIs(w, before, "klip araya");

            Rectangle v1 = w.Row(w.V1);
            Point from = G96Mid(w.Tl.GetItemBounds(w.Clip2)), to = new Point(from.X, v1.Y + v1.Height / 2);
            G96Press(w.Tl, from, to);
            Check("dolu katmanın ortası: çizgi o katmanın hemen üstünde", w.Tl.NewLayerLineY == v1.Y);
            G96Release(w.Tl, to);
            Check("dolu katmana bırakma: hemen üstüne yeni katman, hiçbir klip silinmedi/kısalmadı (" + w.Layers() + ")",
                w.IndexOf(w.TrackOf(w.Clip2)) == w.IndexOf(w.V1) + 1 && w.Doc.FindClip(w.Clip2).DurationMs == 3000 && w.Doc.FindClip(w.Clip1) != null);
            G96UndoIs(w, before, "dolu katmana");

            G79Run(w.Form, "trimClip", new JObject { ["id"] = w.Clip1, ["outMs"] = 1000 });
            string trimmed = w.Json;
            G96DragItem(w, w.Clip2, w.Row(w.V1).Y + 35, 225);   // V1'de 1000'den sonrası boş; 1500'e
            Check("boş yere: aynı katmana girdi (" + w.Layers() + ", " + w.Doc.FindClip(w.Clip2).StartMs + ")", w.TrackOf(w.Clip2) == w.V1 && Math.Abs(w.Doc.FindClip(w.Clip2).StartMs - 1500) <= 60);
            G96UndoIs(w, trimmed, "katmana girme + zaman");
            w.S.Undo();
            Check("kurulum belgesi geri geldi", w.Json == before);
        }

        private static void G96TextAndAudio(G96World w)
        {
            Section("G96-B yazı ve ses");
            string before = w.Json;
            G96DragItem(w, w.Text, w.Row(w.E).Bottom - 2);
            Check("yazı efektin altına indi (" + w.Layers() + ")", w.IndexOf(w.TrackOf(w.Text)) == w.IndexOf(w.E) - 1);
            G96UndoIs(w, before, "yazı");
            G96DragItem(w, w.Audio2, w.Row(w.A).Bottom + 20);
            Check("ses alttaki boşluğa: yeni ses katmanı (" + w.Layers() + ")", w.TrackOf(w.Audio2) != w.A && w.Doc.Tracks.Count(t => t.Kind == "audio") == 2);
            Check("yeni ses katmanı ekranda altta", w.Row(w.TrackOf(w.Audio2)).Y > w.Row(w.A).Y);
            G96UndoIs(w, before, "ses");
            G96DragItem(w, w.Audio1, G96Mid(w.Tl.GetItemBounds(w.Audio1)).Y, 180);   // 1200: 1500'deki klibe biner
            Check("ses kendi katmanında dolu yer → en yakın boş yer (" + w.Doc.FindClip(w.Audio1).StartMs + ")", w.TrackOf(w.Audio1) == w.A && w.Doc.FindClip(w.Audio1).StartMs == 500);
            G96UndoIs(w, before, "ses zaman");
        }

        private static void G96Refusals(G96World w)
        {
            Section("G96-B yasak yerler, Esc, kilit, gizli");
            string before = w.Json;
            Action<string, string, int, string> no = (what, id, y, reason) =>
            {
                Point from = G96Mid(w.Tl.GetItemBounds(id)), to = new Point(from.X, y);
                G96Press(w.Tl, from, to);
                bool shown = w.Tl.DropRefusal != null && w.Tl.DropRefusal.Contains(reason) && w.Tl.Cursor == Cursors.No && w.Tl.NewLayerLineY < 0;
                G96Release(w.Tl, to);
                Check(what + ": yasak imleç + neden, belge aynı", shown && w.Json == before && w.Form.StatusIsError && w.Form.StatusFullText.Contains(reason));
            };
            int audioY = w.Row(w.A).Y + 20;
            no("klip ses bölümüne", w.Clip2, audioY, "yalnız ses konur");
            no("efekt ses bölümüne", w.Fx, audioY, "yalnız ses konur");
            no("yazı ses bölümüne", w.Text, audioY, "yalnız ses konur");
            no("ses görüntü bölümüne", w.Audio1, w.Row(w.V2).Y + 20, "Ses yalnız ses");

            Point a = G96Mid(w.Tl.GetItemBounds(w.Fx)), b = new Point(a.X, w.Row(w.V2).Y + 3);
            G96Press(w.Tl, a, b);
            bool line = w.Tl.NewLayerLineY > 0;
            SendMessage(w.Tl.Handle, WM_KEYDOWN_, (IntPtr)(int)Keys.Escape, IntPtr.Zero);
            Check("Esc sürüklemeyi bıraktı: çizgi ve hayalet kalktı", line && w.Tl.NewLayerLineY < 0 && w.Tl.GhostBounds.Count == 0);
            G96Release(w.Tl, b);
            Check("Esc sonrası bırakma hiçbir şey yapmadı", w.Json == before);

            G79Run(w.Form, "setTrack", new JObject { ["id"] = w.V1, ["locked"] = true });
            before = w.Json;
            no("kilitli katmanın içine", w.Clip2, w.Row(w.V1).Y + 30, "kilitli");
            no("kilitli katmandaki klip oynamaz", w.Clip1, w.Row(w.V1).Y + 30, "kilitli");
            w.S.Undo();
            G79Run(w.Form, "setTrack", new JObject { ["id"] = w.V1, ["hidden"] = true });
            G79Run(w.Form, "trimClip", new JObject { ["id"] = w.Clip1, ["outMs"] = 1000 });
            before = w.Json;
            G96DragItem(w, w.Clip2, w.Row(w.V1).Y + 30, 225);
            Check("gizli katmana bırakılabilir (uyarı ipucunda)", w.TrackOf(w.Clip2) == w.V1);
            G96UndoIs(w, before, "gizli katmana");
            w.S.Undo(); w.S.Undo();
        }

        private static void G96Multi(G96World w)
        {
            Section("G96-B çoklu seçim, kombo, geçiş");
            string before = w.Json;
            w.Tl.SelectByIds(new[] { w.Fx, w.Clip2 });
            G96DragItem(w, w.Clip2, w.Row(w.T).Y + 3);
            int fx = w.IndexOf(w.TrackOf(w.Fx)), cl = w.IndexOf(w.TrackOf(w.Clip2)), tx = w.IndexOf(w.TrackOf(w.Text));
            Check("efekt + klip birlikte yazının üstüne, aralarındaki sıra korundu (" + w.Layers() + ")", tx < fx && fx < cl);
            G96UndoIs(w, before, "çoklu taşıma");

            G79Run(w.Form, "groupItems", new JObject { ["ids"] = new JArray(w.Fx, w.Text), ["label"] = "K" });
            string grouped = w.Json;
            w.Tl.SelectById(w.Text);
            G96DragItem(w, w.Text, w.Row(w.V1).Bottom - 2, 60);
            Check("kombo: iki üye de en alta, sıra korundu, ikisi de aynı kadar kaydı (" + w.Layers() + ")",
                w.IndexOf(w.TrackOf(w.Fx)) == 0 && w.IndexOf(w.TrackOf(w.Text)) == 1 && w.Doc.FindItem(w.Fx).StartMs - 1000 == w.Doc.FindText(w.Text).StartMs - 500 && w.Doc.FindText(w.Text).StartMs > 500);
            G96UndoIs(w, grouped, "kombo taşıma");
            w.S.Undo();

            G79Run(w.Form, "splitAt", new JObject { ["id"] = w.Clip1, ["atMs"] = 2000 });
            string second = w.Doc.FindTrack(w.V1).Clips.First(c => c.Id != w.Clip1).Id;
            G79Run(w.Form, "trimClip", new JObject { ["id"] = w.Clip1, ["outMs"] = 1700 });
            G79Run(w.Form, "moveClip", new JObject { ["id"] = second, ["startMs"] = 1700 });
            G79Run(w.Form, "addTransition", new JObject { ["fromClip"] = w.Clip1, ["toClip"] = second, ["transition"] = "fade", ["durationMs"] = 400 });
            string joined = w.Json;
            w.Tl.SelectById(second);
            Point from = new Point(w.Tl.XAtMs(3200), G96Mid(w.Tl.GetItemBounds(second)).Y);
            G96Drag(w.Tl, from, new Point(from.X, w.Row(w.E).Y + 2));
            Check("klip katman değiştirince geçiş kalktı ve söylendi: " + w.Form.StatusFullText, w.Doc.Tracks.Sum(t => t.Transitions.Count) == 0 && w.Form.StatusFullText.Contains("geçiş kalktı"));
            G96UndoIs(w, joined, "geçişli klip");
            for (int i = 0; i < 4; i++) w.S.Undo();
            Check("kurulum belgesi geri geldi", w.Json == before);
        }

        private static void G96Reach(G96World w)
        {
            Section("G96-E etki cümlesi ve sarı çerçeve");
            w.Tl.SelectById(w.Fx);
            Pump(() => false, 50);
            string main = Path.GetFileNameWithoutExtension(w.Tl.MediaDisplayName);
            string text = w.Form.Inspector.ReachText;
            Check("cümle: " + text, text == "Altındakileri etkiler: " + main + ". Üstünde kaldığı için etkilenmeyen: g96_ust.");
            Check("çerçeve yalnız alttaki klipte", w.Tl.ReachedClipIds.Count == 1 && w.Tl.ReachedClipIds.Contains(w.Clip1));
            Rectangle bar = w.Tl.GetItemBounds(w.Clip1);
            Func<Color> edge = () => { using (var b = new Bitmap(w.Tl.Width, w.Tl.Height)) { w.Tl.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); return b.GetPixel(bar.X + 60, bar.Y); } };
            Color on = edge();
            w.Tl.MoveSelectionOneLayer(true);
            Check("efekt üste çıkınca ikisi de etkilenir: " + w.Form.Inspector.ReachText, w.Tl.ReachedClipIds.Count == 2 && w.Form.Inspector.ReachText == "Altındakileri etkiler: " + main + ", g96_ust.");
            w.S.Undo();
            w.Tl.ClearSelection();
            Pump(() => false, 50);
            Color off = edge();
            Check("çerçeve çizildi (" + on + "), seçim kalkınca silindi (" + off + ")", on != off && w.Tl.ReachedClipIds.Count == 0);
        }

        private static void G96OneLayer(G96World w)
        {
            Section("G96-C bir üst / alt katmana al");
            string before = w.Json;
            Check("kısayollar tabloda ve çakışmasız", new ShortcutMap().Resolve(Keys.Control | Keys.Up) == ShortcutMap.LayerUp && new ShortcutMap().Resolve(Keys.Control | Keys.Down) == ShortcutMap.LayerDown
                && ShortcutMap.Actions.SelectMany(a => a.Defaults).GroupBy(k => k).All(g => g.Count() == 1));
            Func<string, bool, ToolStripItem> menu = (id, up) => w.Tl.BuildItemMenu(id).Items.Cast<ToolStripItem>().First(i => i.Text == (up ? "Bir üst katmana al" : "Bir alt katmana al"));
            w.Tl.SelectById(w.Fx);
            ToolStripItem item = menu(w.Fx, true);
            Check("menüde iki satır, kısayolu yanında", item.Enabled && ((ToolStripMenuItem)item).ShortcutKeyDisplayString.Contains("Ctrl") && menu(w.Fx, false).Enabled);
            item.PerformClick();
            Check("menü: efekt V2'nin üstünde (" + w.Layers() + "), ileti: " + w.Form.StatusFullText, w.IndexOf(w.TrackOf(w.Fx)) == w.IndexOf(w.V2) + 1 && w.Form.StatusFullText == "Bir üst katmana alındı.");
            string up1 = w.Json;
            InvokeCmdKey(w.Form, Keys.Control | Keys.Up);
            Check("Ctrl+↑: yazının da üstünde", w.IndexOf(w.TrackOf(w.Fx)) == w.IndexOf(w.TrackOf(w.Text)) + 1);
            Check("en üstte: 'üst' kapalı, 'alt' açık", !menu(w.Fx, true).Enabled && menu(w.Fx, false).Enabled);
            string top = w.Json;
            InvokeCmdKey(w.Form, Keys.Control | Keys.Up);
            Check("en üstte kısayol belgeyi değiştirmez, söyler", w.Json == top && w.Form.StatusFullText.Contains("en üst"));
            InvokeCmdKey(w.Form, Keys.Control | Keys.Down);
            Check("Ctrl+↓ bir alta indirdi", w.IndexOf(w.TrackOf(w.Fx)) == w.IndexOf(w.V2) + 1);
            w.S.Undo();
            G96UndoIs(w, up1, "Ctrl+↑");
            G96UndoIs(w, before, "menü");
            w.Tl.SelectByIds(new[] { w.Fx, w.Clip2 });
            InvokeCmdKey(w.Form, Keys.Control | Keys.Up);
            Check("çoklu seçim birlikte çıktı, sıra korundu (" + w.Layers() + ")", w.IndexOf(w.TrackOf(w.Fx)) == w.IndexOf(w.TrackOf(w.Clip2)) - 1 && w.IndexOf(w.TrackOf(w.Clip2)) > w.IndexOf(w.TrackOf(w.Text)));
            G96UndoIs(w, before, "çoklu Ctrl+↑");
            w.Tl.SelectById(w.Text);
            Check("yazı en üstte: 'üst' kapalı", !w.Tl.CanMoveLayer(true) && w.Tl.CanMoveLayer(false));
        }

        /// <summary>Kütüphaneden ya da Explorer'dan bırakma: üstünde gezin + bırak (gerçek OLE sürüklemesi yerine olaylar).</summary>
        private static DragDropEffects G96Drop(G96World w, DataObject data, Point at, bool release = true)
        {
            Point screen = w.Tl.PointToScreen(at);
            var args = new DragEventArgs(data, 0, screen.X, screen.Y, DragDropEffects.Copy, DragDropEffects.Copy);
            const System.Reflection.BindingFlags f = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(TimelineView).GetMethod("OnDragEnter", f).Invoke(w.Tl, new object[] { args });
            typeof(TimelineView).GetMethod("OnDragOver", f).Invoke(w.Tl, new object[] { args });
            DragDropEffects effect = args.Effect;
            if (release && effect != DragDropEffects.None) typeof(TimelineView).GetMethod("OnDragDrop", f).Invoke(w.Tl, new object[] { args });
            else if (release) typeof(TimelineView).GetMethod("OnDragLeave", f).Invoke(w.Tl, new object[] { EventArgs.Empty });
            Pump(() => false, 50);
            return effect;
        }

        private static DataObject G96Card(string effect)
        {
            var d = new DataObject();
            d.SetData(typeof(TimelineDropData), new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = effect, Title = effect });
            return d;
        }

        private static void G96Adding(G96World w)
        {
            Section("G96-F ekleme boş katmana; bırakma o katmana");
            w.Tl.ClearSelection();
            string before = w.Json;
            Func<string, EffectItem> last = code => w.Doc.Tracks.SelectMany(t => t.Items).LastOrDefault(i => i.Effect == code);
            Func<string, int> layerOf = code => last(code) == null ? -1 : w.IndexOf(w.TrackOf(last(code).Id));

            // çift tık yolu: kafa 1200'de; E dolu ve zaten en üst videonun altında
            w.Form.Player.Seek(36);
            Pump(() => w.Form.Transport.PlayheadMs == 1200, 2000);
            bool used = w.Form.UseLibraryItem(new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = "shake", Title = "Sarsıntı" });
            Check("kütüphaneden ekle: bütün videoların üstünde, yazının altında (" + w.Layers() + ")", used && layerOf("shake") == w.IndexOf(w.V2) + 1 && layerOf("shake") < w.IndexOf(w.T));
            string one = w.Json;
            w.Form.UseLibraryItem(new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = "glow", Title = "Işıma" });
            Check("aynı ana ikinci efekt: yeni katman, ötekinin üstünde", layerOf("glow") == layerOf("shake") + 1 && w.Tl.LaneCount == 1);
            G96UndoIs(w, one, "ikinci ekleme");
            G96UndoIs(w, before, "ekleme");

            w.Form.Tabs.SelectedIndex = 1;   // gizli sekmede PerformClick çalışmaz
            Pump(() => false, 100);
            w.Form.EffectList.SelectEffect("glow");
            w.Form.EffectList.AddButton.PerformClick();
            w.Form.Tabs.SelectedIndex = 0;
            Check("efekt listesi 'Ekle' de boş katmana (" + w.Layers() + ")", layerOf("glow") == w.IndexOf(w.V2) + 1);
            G96UndoIs(w, before, "liste ekle");

            Rectangle e = w.Row(w.E);
            G96Drop(w, G96Card("shake"), new Point(w.Tl.XAtMs(2500), e.Y + e.Height / 2));
            Check("efekt katmanının boş yerine bırakma: o katmana (" + w.Layers() + ")", last("shake") != null && w.TrackOf(last("shake").Id) == w.E);
            G96UndoIs(w, before, "katmana bırakma");
            G96Drop(w, G96Card("shake"), new Point(w.Tl.XAtMs(1200), e.Y + e.Height / 2));
            Check("dolu yerine bırakma: hemen üstüne yeni katman, eski efekt yerinde (" + w.Layers() + ")", layerOf("shake") == w.IndexOf(w.E) + 1 && w.TrackOf(w.Fx) == w.E);
            G96UndoIs(w, before, "dolu katmana bırakma");
            Rectangle v2 = w.Row(w.V2);
            G96Drop(w, G96Card("shake"), new Point(w.Tl.XAtMs(1200), v2.Y + 2), false);
            Check("araya getirince mavi çizgi görünür", w.Tl.NewLayerLineY == v2.Y);
            G96Drop(w, G96Card("shake"), new Point(w.Tl.XAtMs(1200), v2.Y + 2));
            Check("araya bırakma: yeni katman V2'nin üstünde (" + w.Layers() + ")", layerOf("shake") == w.IndexOf(w.V2) + 1 && w.Tl.NewLayerLineY < 0);
            G96UndoIs(w, before, "araya bırakma");
            G96Drop(w, G96Card("shake"), new Point(w.Tl.XAtMs(1200), v2.Y + v2.Height / 2));
            Check("klibin gövdesine bırakma: klibi etkilesin diye üstüne (" + w.Layers() + ")", layerOf("shake") == w.IndexOf(w.V2) + 1);
            G96UndoIs(w, before, "klibe bırakma");
            Check("ses bölümünde bırakılamaz", G96Drop(w, G96Card("shake"), new Point(w.Tl.XAtMs(1200), w.Row(w.A).Y + 20)) == DragDropEffects.None && w.Json == before);

            // dosya: belli katmana, araya
            var files = new DataObject(DataFormats.FileDrop, new[] { Path.Combine(_dir, "g96_ust.png") });
            G96Drop(w, files, new Point(w.Tl.XAtMs(1000), v2.Y + v2.Height / 2));
            Pump(() => w.Doc.Tracks.Sum(t => t.Clips.Count) == 5, 5000);
            Check("dosya dolu katmana: hemen üstüne yeni katman (" + w.Layers() + ")", w.Doc.Tracks[w.IndexOf(w.V2) + 1].Clips.Count == 1 && !w.Form.StatusFullText.Contains("trk_"));
            G96UndoIs(w, before, "dosya bırakma");
            G96Drop(w, files, new Point(w.Tl.XAtMs(3200), v2.Y + v2.Height / 2));
            Pump(() => w.Doc.Tracks.Sum(t => t.Clips.Count) == 5, 5000);
            Check("dosya katmanın boş yerine: o katmana", w.Doc.FindTrack(w.V2).Clips.Count == 2);
            G96UndoIs(w, before, "dosya katmana");
            G96Drop(w, files, new Point(w.Tl.XAtMs(1000), w.Row(w.V1).Y + 2));
            Pump(() => w.Doc.Tracks.Sum(t => t.Clips.Count) == 5, 5000);
            Check("dosya araya: V1'in hemen üstünde yeni katman (" + w.Layers() + ")", w.Doc.Tracks[w.IndexOf(w.V1) + 1].Clips.Count == 1);
            G96UndoIs(w, before, "dosya araya");
        }

        private static void G96Copies(G96World w)
        {
            Section("G96-F yapıştırma ve çoğaltma");
            string before = w.Json;
            w.Tl.SelectById(w.Clip2);
            w.Form.Player.Seek(30);
            Pump(() => w.Form.Transport.PlayheadMs == 1000, 2000);
            w.Tl.CopySelection();
            w.Tl.PasteAtPlayhead();
            Check("dolu katmana yapıştırma: hemen üstüne yeni katman, istenen anda (" + w.Layers() + ")", w.Doc.Tracks[w.IndexOf(w.V2) + 1].Clips.Count == 1 && w.Doc.Tracks[w.IndexOf(w.V2) + 1].Clips[0].StartMs == 1000 && w.Doc.FindClip(w.Clip2).DurationMs == 3000);
            G96UndoIs(w, before, "yapıştırma");
            w.Form.Player.Seek(96);
            Pump(() => w.Form.Transport.PlayheadMs == 3200, 2000);
            w.Tl.PasteAtPlayhead();
            Check("yer boşsa özgün katmana", w.Doc.FindTrack(w.V2).Clips.Count == 2);
            G96UndoIs(w, before, "boş yere yapıştırma");
            w.Tl.SelectById(w.Fx);
            w.Tl.DuplicateSelection();
            Check("efekt çoğaltma: aynı katmanda hemen arkasına", w.Doc.FindTrack(w.E).Items.Count == 2 && w.Doc.FindTrack(w.E).Items[1].StartMs == 2000);
            string twoFx = w.Json;
            w.Tl.SelectById(w.Fx);
            w.Tl.DuplicateSelection();
            Check("arkası doluysa üstüne yeni katman, aynı anda (" + w.Layers() + ")", w.Doc.Tracks[w.IndexOf(w.E) + 1].Items.Count == 1 && w.Doc.Tracks[w.IndexOf(w.E) + 1].Items[0].StartMs == 2000);
            G96UndoIs(w, twoFx, "ikinci çoğaltma");
            G96UndoIs(w, before, "çoğaltma");
            w.Tl.SelectByIds(new[] { w.Fx, w.Text });
            w.Tl.DuplicateSelection();
            EffectItem fx = w.Doc.FindTrack(w.E).Items.Last();
            TextItem tx = w.Doc.FindTrack(w.T).Texts.Last();
            Check("birlikte çoğaltma: her kopya özgününün hemen arkasında (" + tx.StartMs + ", " + fx.StartMs + ")", tx.StartMs == 1500 && fx.StartMs == 2000);
            G96UndoIs(w, before, "birlikte çoğaltma");
        }

        private static void G96ClickAt(TimelineView t, Point p)
        {
            MouseMsg(t, WM_MOUSEMOVE_, 0, p.X, p.Y);
            MouseMsg(t, WM_LBUTTONDOWN, MK_LBUTTON_, p.X, p.Y);
            MouseMsg(t, WM_LBUTTONUP, 0, p.X, p.Y);
            Pump(() => false, 60);
        }

        private static Point G96Center(Rectangle r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }

        private static void G96Headers(G96World w)
        {
            Section("G96-D katman başlıkları");
            TimelineView t = w.Tl;
            string before = w.Json;
            string pic = Path.Combine(_dir, "g96_ust.png"), wav = Path.Combine(_dir, "g96_ses.wav");
            Action<long> head = ms => { w.Form.Player.Seek(ms * 30 / 1000); Pump(() => w.Form.Transport.PlayheadMs == ms, 2000); };
            Action close = () => { if (w.Form.LayerAddMenu.Visible) w.Form.LayerAddMenu.Close(); Pump(() => false, 30); };

            // yerleşim: her satırda "+", hiçbir düğme taşmıyor / binmiyor
            bool fits = true;
            foreach (UiLanguage lang in new[] { UiLanguage.English, UiLanguage.Turkish })
            {
                UiText.SetLanguage(lang);
                foreach (Track tr in w.Doc.Tracks)
                {
                    Rectangle row = w.Row(tr.Id);
                    List<Rectangle> b = new[] { "mute", "solo", "lock", "hide", "add", "delete" }.Select(p => t.GetTrackButtonBounds(tr.Id, p)).Where(r => !r.IsEmpty).ToList();
                    fits &= b.All(r => row.Contains(r)) && b.All(r => b.Count(o => o.IntersectsWith(r)) == 1) && !t.GetTrackButtonBounds(tr.Id, "add").IsEmpty;
                }
            }
            Check("bütün başlık düğmeleri satırının içinde, birbirine binmiyor (TR + EN)", fits);
            Check("'+' düğmeleri alt alta hizalı", w.Doc.Tracks.Select(tr => t.GetTrackButtonBounds(tr.Id, "add").X).Distinct().Count() == 1);

            // yazı
            head(2000);
            G96ClickAt(t, G96Center(t.GetTrackButtonBounds(w.T, "add")));
            Check("yazı '+': boş yere, O katmana, oynatma kafasına", w.Doc.FindTrack(w.T).Texts.Count == 2 && w.Doc.FindTrack(w.T).Texts[1].StartMs == 2000);
            G96UndoIs(w, before, "yazı +");
            head(1000);
            G96ClickAt(t, G96Center(t.GetTrackButtonBounds(w.T, "add")));
            Check("yazı '+' dolu yerde: hemen üstüne yeni katman (" + w.Layers() + ")", w.Doc.Tracks[w.IndexOf(w.T) + 1].Kind == "text" && w.Doc.Tracks[w.IndexOf(w.T) + 1].Texts[0].StartMs == 1000);
            G96UndoIs(w, before, "yazı + dolu");

            // efekt: menü → kategori → efekt
            G96ClickAt(t, G96Center(t.GetTrackButtonBounds(w.E, "add")));
            var cats = w.Form.LayerAddMenu.Items.OfType<ToolStripMenuItem>().ToList();
            Check("efekt '+': kategorili menü açıldı (" + string.Join(", ", cats.Select(c => c.Text)) + ")", w.Form.LayerAddMenu.Visible && cats.Count >= 5 && cats.All(c => c.DropDownItems.Count > 0));
            ToolStripItem shake = cats.SelectMany(c => c.DropDownItems.Cast<ToolStripItem>()).First(i => i.Text == EffectText.Name(Effects.Resolve("shake")));
            close();
            shake.PerformClick();
            Pump(() => false, 50);
            EffectItem added = w.Doc.AllEffectItems().FirstOrDefault(i => i.Effect == "shake");
            Check("menüden seçilen efekt dolu katmanın hemen üstünde, kafada (" + w.Layers() + ")", added != null && added.StartMs == 1000 && w.IndexOf(w.TrackOf(added.Id)) == w.IndexOf(w.E) + 1);
            G96UndoIs(w, before, "efekt +");

            // video: menü → dosya / üretici
            head(3200);
            string filter = null;
            w.Form.PickFilesOverride = f => { filter = f; return new[] { pic }; };
            G96ClickAt(t, G96Center(t.GetTrackButtonBounds(w.V2, "add")));
            ToolStripItem file = w.Form.LayerAddMenu.Items[0], generator = w.Form.LayerAddMenu.Items[2];
            bool open = w.Form.LayerAddMenu.Visible;
            close();
            file.PerformClick();
            Pump(() => w.Doc.FindTrack(w.V2).Clips.Count == 2, 5000);
            Check("video '+': menü, dosya süzgeci yalnız video/görsel, klip O katmanda", open && filter != null && filter.Contains("*.png") && !filter.Contains("*.wav") && w.Doc.FindTrack(w.V2).Clips.Count == 2 && w.Doc.FindTrack(w.V2).Clips.Last().StartMs == 3200);
            G96UndoIs(w, before, "video + dosya");
            G96ClickAt(t, G96Center(t.GetTrackButtonBounds(w.V2, "add")));
            generator = w.Form.LayerAddMenu.Items[2];
            close();
            generator.PerformClick();
            Pump(() => false, 50);
            Check("video '+' → üretici (" + generator.Text + ") O katmanda", w.Doc.FindTrack(w.V2).Clips.Any(c => c.Generator != null && c.StartMs == 3200));
            G96UndoIs(w, before, "video + üretici");

            // "+ Ekle": son klibin sağı
            w.Form.PickFilesOverride = f => { filter = f; return new[] { wav }; };
            Rectangle after = t.GetInviteBounds(w.A);
            Check("ses katmanında '+ Ekle' son klibin hemen sağında", !after.IsEmpty && after.X >= t.GetItemBounds(w.Audio2).Right && after.X - t.GetItemBounds(w.Audio2).Right < 12);
            G96ClickAt(t, G96Center(after));
            Pump(() => w.Doc.FindTrack(w.A).Clips.Count == 3, 5000);
            Check("'+ Ekle': ses klibin bittiği ana (2500) eklendi, süzgeç yalnız ses", w.Doc.FindTrack(w.A).Clips.Count == 3 && w.Doc.FindTrack(w.A).Clips.Last().StartMs == 2500 && filter.Contains("*.wav") && !filter.Contains("*.png"));
            G96UndoIs(w, before, "+ Ekle");
            w.Form.PickFilesOverride = null;
            Rectangle again = t.GetInviteBounds(w.A);
            G96Drag(t, G96Center(again), new Point(again.X + 60, again.Y - 120));
            Check("'+ Ekle' üstünden başlayan sürükleme dikdörtgen seçimdir, ekleme yapmaz", w.Json == before);

            // "+ Katman ekle" + boş katman daveti
            G96ClickAt(t, G96Center(t.AddLayerBounds));
            ContextMenuStrip menu = t.OpenMenu;
            Check("'+ Katman ekle' dört tür soruyor: " + (menu == null ? "menü yok" : string.Join(" | ", menu.Items.Cast<ToolStripItem>().Select(i => i.Text))), menu != null && menu.Items.Count == 4);
            if (menu != null) { ToolStripItem text = menu.Items[2]; menu.Close(); text.PerformClick(); }
            Pump(() => false, 50);
            string empty = w.Doc.Tracks.Last(x => x.Kind == "text").Id;
            Check("boş yazı katmanı açıldı, ileti: " + w.Form.StatusFullText, w.Doc.FindTrack(empty).Texts.Count == 0 && w.Form.StatusFullText == "Yazı katmanı eklendi.");
            Rectangle invite = t.GetInviteBounds(empty);
            G96ClickAt(t, G96Center(invite));
            Check("boş katmandaki '+ Yazı ekle' oraya ekledi", !invite.IsEmpty && w.Doc.FindTrack(empty).Texts.Count == 1);
            w.S.Undo(); w.S.Undo();

            // başlığı sürükleme = moveTrack
            Rectangle e = w.Row(w.E), v2 = w.Row(w.V2);
            var from = new Point(30, e.Y + 8);
            G96Press(t, from, new Point(30, v2.Y + 3));
            G96Release(t, new Point(30, v2.Y + 3));
            Check("başlık yukarı sürüklendi: efekt katmanı V2'nin üstünde (" + w.Layers() + ")", w.IndexOf(w.E) == w.IndexOf(w.V2) + 1 && w.S.History.Last().Command == "moveTrack");
            G96UndoIs(w, before, "başlık sürükleme");

            // kilit / gizle iletileri adla
            G96ClickAt(t, G96Center(t.GetTrackButtonBounds(w.V2, "lock")));
            Check("kilit iletisi adla: " + w.Form.StatusFullText, w.Form.StatusFullText.StartsWith("Video 2 kilitlendi"));
            head(1000);
            G96ClickAt(t, G96Center(t.GetTrackButtonBounds(w.V2, "add")));
            Check("kilitli katmanda '+' eklemez, söyler", w.Form.StatusFullText.Contains("kilitli") && t.GetInviteBounds(w.V2).IsEmpty);
            w.S.Undo();
            Check("motorun hata metnindeki iz kimliği ada döner", t.WithoutTrackIds("'" + w.V2 + "' izi ve 'trk_yok'") == "'Video 2' izi ve 'katman'");
            Check("başlık ipucunda kimlik yok", !((string)typeof(TimelineView).GetMethod("TrackTip", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(t, new object[] { w.Doc.FindTrack(w.V2) })).Contains("trk_"));
            Check("kurulum belgesi yerinde", w.Json == before);
        }

        /// <summary>Tuşu kontrolün ProcessCmdKey zincirine verir (kontrolden forma), gerçek tuş basışındaki gibi.</summary>
        private static void G96Key(Control c, Keys key)
        {
            var args = new object[] { new Message(), key };
            typeof(Control).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(c, args);
            Application.DoEvents();
        }

        private static void G96Keyboard(G96World w)
        {
            Section("G96-D klavye ve ekran okuyucu");
            TimelineView t = w.Tl;
            string before = w.Json;
            ForceForeground(w.Form);
            t.Focus();
            Pump(() => t.Focused, 1000);
            AccessibleObject acc = t.AccessibilityObject;
            List<AccessibleObject> buttons = Enumerable.Range(0, acc.GetChildCount()).Select(acc.GetChild).Where(a => a != null && a.Role == AccessibleRole.PushButton && a.Name != null && a.Name.Contains(": ")).ToList();
            Check("ekran okuyucu her katmanın '+' düğmesini adıyla görüyor (" + buttons.Count + " düğme)", w.Doc.Tracks.All(tr => buttons.Any(b => b.Name == t.TrackName(tr) + ": " + UiText.T("timeline.addHereTip"))) && buttons.Any(b => b.Name == UiText.T("timeline.addLayerName")));
            Check("adlarda iç kimlik yok, dikdörtgenler dolu", buttons.All(b => !b.Name.Contains("trk_") && b.Bounds.Width > 0 && b.Bounds.Height > 0));
            G96Key(t, Keys.Tab);
            Check("Tab başlıklara girdi: " + t.FocusedHeaderName, t.FocusedHeaderName != null);
            var seen = new HashSet<string> { t.FocusedHeaderName };
            for (int i = 0; i < 40; i++) { G96Key(t, Keys.Right); seen.Add(t.FocusedHeaderName); }
            Check("oklarla bütün düğmeler gezildi (" + seen.Count + " / " + buttons.Count + "), son: " + t.FocusedHeaderName, seen.Count == buttons.Count && t.FocusedHeaderName == UiText.T("timeline.addLayerName"));
            G96Key(t, Keys.Up);
            string audio = t.FocusedHeaderName;
            Func<Color> ring = () => { using (var b = new Bitmap(t.Width, t.Height)) { t.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); Rectangle r = t.GetTrackButtonBounds(w.A, "add"); return b.GetPixel(r.X + r.Width / 2, r.Y - UiTheme.FocusRingGap - 1); } };
            Color with = ring();
            G96Key(t, Keys.Escape);
            Color without = ring();
            Check("↑ ses katmanının '+'sına geldi (" + audio + "); odak halkası çiziliyor, Esc kaldırıyor", audio == t.TrackName(w.Doc.FindTrack(w.A)) + ": " + UiText.T("timeline.addHereTip") && t.FocusedHeaderName == null && with != without);
            G96Key(t, Keys.Tab);
            while (!t.FocusedHeaderName.StartsWith("Yazı: Bu katmana")) G96Key(t, Keys.Right);
            G96Key(t, Keys.Enter);
            Pump(() => false, 60);
            Check("Enter '+'ya bastı: yazı eklendi", w.Doc.Tracks.Sum(x => x.Texts.Count) == 2);
            G96UndoIs(w, before, "klavyeyle ekleme");
        }

        private static void G96EdgeScroll(Media video)
        {
            Section("G96-B 10+ katmanda kenara sürükleyince dikey kaydırma");
            using (G96World w = G96New(video))
            {
                for (int i = 0; i < 7; i++) G79Run(w.Form, "addTrack", new JObject { ["kind"] = "text", ["index"] = 4 + i });
                w.Tl.Height = 300;
                Pump(() => false, 100);
                w.Tl.ScrollTracksBy(-10000);
                w.Tl.ScrollTracksBy(w.Row(w.E).Y - w.Tl.HeaderHeight - 120);   // efekt izi görünsün
                Point from = G96Mid(w.Tl.GetItemBounds(w.Fx)), top = new Point(from.X, w.Tl.HeaderHeight + 2);
                int rowBefore = w.Row(w.V1).Y;
                G96Press(w.Tl, from, top);
                Pump(() => w.Row(w.Doc.Tracks.Last(t => t.Kind != "audio").Id).Y >= w.Tl.HeaderHeight, 6000);
                Check("fare kenarda dururken satırlar aşağı kaydı (" + (w.Row(w.V1).Y - rowBefore) + " px), en üst katman göründü", w.Row(w.V1).Y > rowBefore + 60);
                Pump(() => w.Tl.NewLayerLineY >= 0, 500);
                G96Release(w.Tl, top);
                Check("en üste bırakıldı: efekt en üst görüntü katmanında (" + w.IndexOf(w.TrackOf(w.Fx)) + ")", w.IndexOf(w.TrackOf(w.Fx)) == w.Doc.Tracks.FindLastIndex(t => t.Kind != "audio"));
            }
        }
    }
}
