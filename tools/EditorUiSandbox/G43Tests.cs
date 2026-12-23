using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    // G43 testleri: her kontrol GERÇEK fare yolundan (pencere mesajı) ve TEK Ctrl+Z ile geri alma doğrulamasıyla.
    internal static partial class Program
    {
        private static ProjectDocument _g43Initial;

        private static void G43Undo(G43Project p) { InvokeCmdKey(p.Form, Keys.Control | Keys.Z); Pump(() => false, 30); }

        /// <summary>Belgeyi kurulum anındaki haline döndürür (kontroller birbirini bozmasın) ve seçimi/kafayı sıfırlar.</summary>
        private static void G43Reset(G43Project p)
        {
            if (_g43Initial == null) _g43Initial = p.S.Snapshot();
            p.S.ReplaceDocument(_g43Initial, "g43-reset");
            p.Tl.SelectById(null);
            p.Tl.ModifierOverride = Keys.Alt;
            p.Tl.PixelsPerSecond = 100;
            p.Tl.ScrollMs = 0;
            p.Form.Player.Seek(0);
            Pump(() => false, 60);
        }

        private static ClipItem Clip43(G43Project p, string id) { return p.S.Document.FindClip(id); }

        private static long End43(G43Project p, string id) { return Timeline.ClipEndMs(p.S.Document.FindClip(id)); }

        private static Point MidOf(Rectangle r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }

        /// <summary>Çubuğun SOL kenar tutamağı bölgesinden (3 px içerden), dxPx kadar sürükler.</summary>
        private static void DragLeftEdge(G43Project p, string id, int dxPx)
        {
            Rectangle r = p.Tl.GetItemBounds(id);
            int y = r.Y + r.Height / 2;
            TlDrag(p.Tl, r.Left + 2, y, r.Left + 2 + dxPx, y);
        }

        private static void DragRightEdge(G43Project p, string id, int dxPx)
        {
            Rectangle r = p.Tl.GetItemBounds(id);
            int y = r.Y + r.Height / 2;
            TlDrag(p.Tl, r.Right - 3, y, r.Right - 3 + dxPx, y);
        }

        // ---------------------------------------------------------------- 1) çizim: her iz doğru satırda, öğeler doğru x'te

        private static void G43Layout(G43Project p)
        {
            Section("G43/1) Çok izli çizim: her iz bir satır, öğeler doğru x ve doğru satırda");
            TimelineView tl = p.Tl;
            ProjectDocument doc = p.S.Document;
            Check("izler: 2 video + efekt + ses + yazı = 5; kamerada anahtar var → kamera satırı: " + tl.RowCount + " satır", doc.Tracks.Count == 5 && tl.RowCount == 6);

            // ekranda üstte görünen = listenin SONU: başlıkların y sırası, iz listesinin tersi olmalı
            // (G43-b: SES izleri görüntüye girmediği için ekranda en altta; öteki izlerde listenin SONU en üstte)
            var visual = doc.Tracks.Where(t => t.Kind != ProjectDocument.AudioKind).ToList();
            var ys = visual.Select(t => tl.GetTrackHeaderBounds(t.Id).Y).ToList();
            bool reversed = true;
            for (int i = 1; i < ys.Count; i++) if (ys[i] >= ys[i - 1]) reversed = false;
            Check("satır sırası: görüntü izlerinde listenin SONU ekranda en üstte (y: " + string.Join(" > ", ys) + ")", reversed);

            bool ok = true;
            var bad = new List<string>();
            foreach (string id in new[] { "cl_1", "cl_2", "cl_3", "cl_4", "tx_1", "fx_1", "fx_2" })
            {
                Rectangle r = tl.GetItemBounds(id);
                long start, len;
                Track t;
                ClipItem c = doc.FindClip(id, out t);
                TextItem x = c == null ? doc.FindText(id, out t) : null;
                EffectItem e = c == null && x == null ? doc.FindItem(id) : null;
                if (c != null) { start = c.StartMs; len = Timeline.ClipLengthMs(c); }
                else if (x != null) { start = x.StartMs; len = x.DurationMs; }
                else { start = e.StartMs; len = e.Envelope.TotalMs; t = doc.EffectsTrack; }
                Rectangle hdr = tl.GetTrackHeaderBounds(t.Id);
                bool xOk = Math.Abs(r.X - tl.XAtMs(start)) <= 1 && Math.Abs(r.Width - (int)Math.Round(len * tl.PixelsPerSecond / 1000.0)) <= 1;
                bool yOk = r.Top >= hdr.Top && r.Bottom <= hdr.Bottom;
                if (!xOk || !yOk) { ok = false; bad.Add(id + " x" + (xOk ? "✓" : "✗") + " y" + (yOk ? "✓" : "✗") + " " + r + " / satır " + hdr); }
            }
            Check("7 öğe doğru satırda ve doğru x'te (±1 px)" + (bad.Count > 0 ? ": " + string.Join("; ", bad) : ""), ok);
            Check("bir klibin bitişi = başlangıç + süre: cl_2 (1000..4000) x = XAtMs(4000)", Math.Abs(tl.GetItemBounds("cl_2").Right - tl.XAtMs(4000)) <= 1);
            Check("küçük resimler yüklendi (video A: " + tl.ThumbnailCount + ") ve dalga formu var (" + tl.WaveformBucketCount + " kova)", tl.ThumbnailCount > 0 && tl.WaveformBucketCount > 0);
            Check("ses izi görüntü izlerinin hepsinin ALTINDA (G43-b); video B video A'nın üstünde",
                tl.GetTrackHeaderBounds(p.TrackAudio).Y > tl.GetTrackHeaderBounds(p.TrackA).Y && tl.GetTrackHeaderBounds(p.TrackB).Y < tl.GetTrackHeaderBounds(p.TrackA).Y);
        }

        // ---------------------------------------------------------------- 2) ekran görüntüleri

        private static void G43Screens(G43Project p)
        {
            Section("G43/2) Ekran görüntüleri: bir klip seçili + tutamaklar + elmaslar");
            TimelineView tl = p.Tl;
            tl.SelectById("cl_2");
            Pump(() => false, 120);
            foreach (bool light in new[] { false, true })
            {
                MyProject.UI.UiTheme.SetTheme(light ? MyProject.UI.ThemeKind.Light : MyProject.UI.ThemeKind.Dark);
                Pump(() => false, 150);
                string suffix = light ? "light" : "dark";
                // 1) çizimden tutamak/elmas doğrulaması (GDI çizimi DrawToBitmap'te doğru çıkar)
                Rectangle r = tl.GetItemBounds("cl_2");
                Point d600 = tl.GetDiamondCenter("cl_2", 600);
                using (var bmp = new Bitmap(tl.Width, tl.Height))
                {
                    tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                    Color accent = MyProject.UI.UiTheme.Accent;
                    Color left = bmp.GetPixel(r.Left + 2, r.Top + r.Height / 2), right = bmp.GetPixel(r.Right - 3, r.Top + r.Height / 2);
                    Check(suffix + ": seçili klibin İKİ kenarında Accent renkli tutamak (sol " + left.Name + ", sağ " + right.Name + ")", Near(left, accent) && Near(right, accent));
                    Color dc = bmp.GetPixel(d600.X, d600.Y);
                    Check(suffix + ": keyframe elması çubuğun alt kenarında çiziliyor (merkez piksel " + dc.Name + ")", Math.Abs(dc.R - bmp.GetPixel(d600.X + 8, d600.Y).R) + Math.Abs(dc.G - bmp.GetPixel(d600.X + 8, d600.Y).G) > 10);
                }
                string png = Path.Combine(_dir, "screen_g43_" + suffix + ".png");
                string how;
                try { how = SandboxShared.ScreenCapture.Capture(p.Form, png, Application.DoEvents); }
                catch (System.ComponentModel.Win32Exception ex) { how = "alınamadı: " + ex.Message; }
                Console.WriteLine("    screen_g43_" + suffix + ".png (" + how + ") → " + png);
                // zaman çizgisinin kendi çizimi de ayrıca kaydedilir (GL kontrolü ekran görüntüsünde siyah olabilir)
                using (var bmp = new Bitmap(tl.Width, tl.Height))
                {
                    tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                    string tlPng = Path.Combine(_dir, "g43_timeline_" + suffix + ".png");
                    bmp.Save(tlPng, System.Drawing.Imaging.ImageFormat.Png);
                    Check("g43_timeline_" + suffix + ".png yazıldı → " + tlPng, File.Exists(tlPng));
                }
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 120);
        }

        private static bool Near(Color a, Color b) { return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 40; }

        // ---------------------------------------------------------------- 3) kırpma (kenar tutamakları)

        private static void G43Trim(G43Project p)
        {
            Section("G43/3) Kenar tutamaklarıyla kırpma (gerçek fare), her biri TEK Ctrl+Z");
            TimelineView tl = p.Tl;
            G43Reset(p);

            // --- imleç: kenarın üstünde ↔ (SizeWE), gövdede normal
            Rectangle hb = tl.GetItemBounds("cl_2");
            G43SendMessage(tl.Handle, G43_WM_MOUSEMOVE, IntPtr.Zero, G43Lp(hb.Left + 2, hb.Y + hb.Height / 2));
            Application.DoEvents();
            bool leftArrow = tl.Cursor == Cursors.SizeWE;
            G43SendMessage(tl.Handle, G43_WM_MOUSEMOVE, IntPtr.Zero, G43Lp(hb.Right - 2, hb.Y + hb.Height / 2));
            Application.DoEvents();
            bool rightArrow = tl.Cursor == Cursors.SizeWE;
            G43SendMessage(tl.Handle, G43_WM_MOUSEMOVE, IntPtr.Zero, G43Lp(hb.X + hb.Width / 2, hb.Y + hb.Height / 2));
            Application.DoEvents();
            Check("imleç: klibin sol ve sağ kenarında ↔, ortada normal", leftArrow && rightArrow && tl.Cursor != Cursors.SizeWE);

            // --- klip sol kenar: baş kırp (in + start birlikte, sağ kenar yerinde)
            string before = p.S.Document.ToJson();
            long rev = p.S.Revision;
            long endBefore = End43(p, "cl_2");
            DragLeftEdge(p, "cl_2", 50);   // 50 px = 500 ms
            ClipItem c2 = Clip43(p, "cl_2");
            Check("sol kenar +50 px: startMs 1000→1500 ve inMs 0→500 (bulunan " + c2.StartMs + " / " + c2.InMs + ")", c2.StartMs == 1500 && c2.InMs == 500);
            Check("sağ kenar YERİNDE (bitiş " + End43(p, "cl_2") + " ≈ " + endBefore + ", ±1)", Math.Abs(End43(p, "cl_2") - endBefore) <= 1);
            Check("baş kırpma = TEK komut grubu (revision +1; bulunan +" + (p.S.Revision - rev) + ")", p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z baş kırpmayı tamamen geri aldı (belge aynı)", p.S.Document.ToJson() == before);

            // --- sağ kenar: son kırp
            rev = p.S.Revision;
            DragRightEdge(p, "cl_2", -40);
            c2 = Clip43(p, "cl_2");
            Check("sağ kenar −40 px: outMs 3000→2600, startMs aynı (bulunan out " + c2.OutMs + ", start " + c2.StartMs + ")", c2.OutMs == 2600 && c2.StartMs == 1000 && p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z son kırpmayı geri aldı", p.S.Document.ToJson() == before);

            // --- tam 1 kare doğruluğu (30 fps): ~1 kare = 3,3 px; 4 px sürükle → kaynakta 33/34 ms
            DragRightEdge(p, "cl_2", -4);
            long delta = 3000 - Clip43(p, "cl_2").OutMs;
            Check("kenarı ~1 kare (4 px) sürüklemek kaynakta TAM 1 kare: " + delta + " ms (33 ya da 34)", delta == 33 || delta == 34);
            G43Undo(p);
            DragLeftEdge(p, "cl_2", 4);
            delta = Clip43(p, "cl_2").InMs;
            Check("sol kenarda da 1 kare: inMs " + delta + " (33 ya da 34), startMs " + Clip43(p, "cl_2").StartMs, (delta == 33 || delta == 34) && Clip43(p, "cl_2").StartMs == 1000 + delta);
            G43Undo(p);

            // --- yakalama açıkken kafaya 0 ms hatayla oturur
            p.Form.Player.Seek(75);   // 2500 ms
            Pump(() => p.Form.Transport.PlayheadMs == 2500, 2000);
            long head = p.Form.Transport.PlayheadMs;
            tl.ModifierOverride = Keys.None;
            Rectangle r = tl.GetItemBounds("cl_2");
            int snapFrom = r.Right - 3;
            int snapTo = tl.XAtMs(head) + 3;   // kafanın 3 px ötesine bırak → 8 px içinde yapışmalı
            TlDrag(tl, snapFrom, r.Y + r.Height / 2, snapTo, r.Y + r.Height / 2);
            Check("yakalama açık: sağ kenar oynatma kafasına 0 ms hatayla oturdu (bitiş " + End43(p, "cl_2") + ", kafa " + head + ")", End43(p, "cl_2") == head);
            G43Undo(p);
            tl.ModifierOverride = Keys.Alt;

            // --- kaynağın dışına uzatılamaz: sağa
            Must43(p.S.Execute("trimClip", new JObject { ["id"] = "cl_2", ["outMs"] = 2000 }), "trim");
            DragRightEdge(p, "cl_2", 500);   // 5 sn öteye
            c2 = Clip43(p, "cl_2");
            Check("sağa uzatma kaynağın sonunda durdu (outMs " + c2.OutMs + " = medya süresi " + p.VideoB.DurationMs + ")", c2.OutMs == p.VideoB.DurationMs);
            // --- sola
            Must43(p.S.Execute("trimClip", new JObject { ["id"] = "cl_2", ["inMs"] = 1000 }), "trim");
            DragLeftEdge(p, "cl_2", -500);
            c2 = Clip43(p, "cl_2");
            Check("sola uzatma kaynağın başında durdu (inMs " + c2.InMs + " = 0, startMs " + c2.StartMs + " = 0)", c2.InMs == 0 && c2.StartMs == 0);
            G43Reset(p);

            // --- komşuya binerek uzatılamaz: cl_3 (4500) komşu; cl_2 sonu 4000 → sağa uzatma 4500'de durur (kaynak 3000'de bitiyor)
            Must43(p.S.Execute("trimClip", new JObject { ["id"] = "cl_2", ["outMs"] = 1000 }), "trim");
            DragRightEdge(p, "cl_2", 900);
            Check("kaynak sınırı: uzatma medyanın sonunda (out " + Clip43(p, "cl_2").OutMs + ") — komşu görüntüye binmedi", Clip43(p, "cl_2").OutMs <= p.VideoB.DurationMs && End43(p, "cl_2") <= 4500);
            G43Reset(p);

            // --- görüntü klibi: süre
            DragRightEdge(p, "cl_3", 50);
            Check("görüntü klibi sağ kenar +50 px: durationMs 3000→3500 (bulunan " + Clip43(p, "cl_3").DurationMs + ")", Clip43(p, "cl_3").DurationMs == 3500);
            G43Undo(p);
            DragLeftEdge(p, "cl_3", 50);
            Check("görüntü klibi sol kenar +50 px: start 4500→5000, süre 3000→2500, sağ kenar yerinde", Clip43(p, "cl_3").StartMs == 5000 && Clip43(p, "cl_3").DurationMs == 2500 && End43(p, "cl_3") == 7500);
            G43Undo(p);

            // --- yazı: süre
            DragRightEdge(p, "tx_1", 50);
            Check("yazı sağ kenar +50 px: süre 2000→2500", p.S.Document.FindText("tx_1").DurationMs == 2500);
            G43Undo(p);
            DragLeftEdge(p, "tx_1", 50);
            TextItem tx = p.S.Document.FindText("tx_1");
            Check("yazı sol kenar +50 px: start 1500→2000, süre 1500, bitiş 3500 yerinde (" + tx.StartMs + "+" + tx.DurationMs + ")", tx.StartMs == 2000 && tx.DurationMs == 1500);
            G43Undo(p);

            // --- efekt: sol kenar = başlangıç, sağ kenar yerinde, tutma süresi uyarlanır
            Must43(p.S.Execute(Add("wave", 2500, "\"envelope\":{\"attackMs\":50,\"holdMs\":400,\"decayMs\":200,\"curve\":\"exp\"}")), "fx_3");
            Pump(() => false, 60);
            EffectItem fx = p.S.Document.FindItem("fx_3");
            long fxEnd = fx.StartMs + fx.Envelope.TotalMs;
            int hold = fx.Envelope.HoldMs;
            DragLeftEdge(p, "fx_3", 5);   // +50 ms
            fx = p.S.Document.FindItem("fx_3");
            Check("efekt sol kenar +5 px: start 2500→2550, bitiş yerinde (" + (fx.StartMs + fx.Envelope.TotalMs) + " = " + fxEnd + "), tutma " + hold + "→" + fx.Envelope.HoldMs,
                fx.StartMs == 2550 && fx.StartMs + fx.Envelope.TotalMs == fxEnd && fx.Envelope.HoldMs == hold - 50);
            G43Undo(p);
            DragLeftEdge(p, "fx_3", -500);
            fx = p.S.Document.FindItem("fx_3");
            Check("efekt sol kenarı çok sola: başlangıç 0'da durur, bitiş yerinde (" + fx.StartMs + ")", fx.StartMs == 0 && fx.StartMs + fx.Envelope.TotalMs == fxEnd);
            G43Undo(p);

            // --- bilerek-boz: hız anahtarlı klipte baş kırpma yok
            Must43(p.S.Execute("setKeyframe", new JObject { ["id"] = "cl_1", ["path"] = "speed", ["tMs"] = 0, ["v"] = 1.0 }), "kf");
            Must43(p.S.Execute("setKeyframe", new JObject { ["id"] = "cl_1", ["path"] = "speed", ["tMs"] = 1000, ["v"] = 2.0 }), "kf");
            Pump(() => false, 60);
            rev = p.S.Revision;
            DragLeftEdge(p, "cl_1", 30);
            Check("bilerek-boz: hızı anahtarlı klibin sol kenarı kırpılamaz (belge değişmedi, durum çubuğunda açıklama)", p.S.Revision == rev && Clip43(p, "cl_1").StartMs == 0);
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 4) taşıma, iz değiştirme, çoklu taşıma, kombo

        private static void G43MoveAndTracks(G43Project p)
        {
            Section("G43/4) Taşıma, iz değiştirme, çoklu taşıma, kombo");
            TimelineView tl = p.Tl;
            G43Reset(p);

            string before = p.S.Document.ToJson();
            long rev = p.S.Revision;
            Rectangle r = tl.GetItemBounds("cl_4");
            TlDrag(tl, r.X + 40, r.Y + r.Height / 2, r.X + 140, r.Y + r.Height / 2);
            Check("ses klibi +100 px: startMs 500→1500, TEK komut", Clip43(p, "cl_4").StartMs == 1500 && p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z taşımayı geri aldı", p.S.Document.ToJson() == before);

            // sürüklerken komut yok
            rev = p.S.Revision;
            TlDown(tl, r.X + 40, r.Y + r.Height / 2);
            TlMove(tl, r.X + 90, r.Y + r.Height / 2);
            TlMove(tl, r.X + 140, r.Y + r.Height / 2);
            bool quiet = p.S.Revision == rev;
            TlMove(tl, r.X + 40, r.Y + r.Height / 2);   // başladığı yere geri götür
            TlUp(tl, r.X + 40, r.Y + r.Height / 2);   // başladığı yerde bırak = hareket yok
            Application.DoEvents();
            Check("sürüklerken belgeye komut gitmedi (yalnız hayalet çizilir); başa bırakınca da komut yok", quiet && p.S.Revision == rev);

            // bilerek-boz: ses klibi video izine bırakılamaz
            r = tl.GetItemBounds("cl_4");
            Rectangle videoBar = tl.GetItemBounds("cl_1");
            TlDown(tl, r.X + 40, r.Y + r.Height / 2);
            TlMove(tl, r.X + 80, (r.Y + videoBar.Y) / 2);
            TlMove(tl, r.X + 80, videoBar.Y + videoBar.Height / 2);
            bool noCursor = tl.Cursor == Cursors.No;
            TlUp(tl, r.X + 80, videoBar.Y + videoBar.Height / 2);
            Application.DoEvents();
            Track at;
            p.S.Document.FindClip("cl_4", out at);
            Check("bilerek-boz: ses klibini video izine bırakmak reddedilir (imleç 'yasak', klip ses izinde kaldı, belge aynı)", noCursor && at.Id == p.TrackAudio && p.S.Document.ToJson() == before);

            // görüntü klibi başka video izine (aynı tür) geçer
            r = tl.GetItemBounds("cl_3");
            Rectangle trackA = tl.GetItemBounds("cl_1");
            TlDrag(tl, r.X + 20, r.Y + r.Height / 2, r.X + 20, trackA.Y + trackA.Height / 2);
            p.S.Document.FindClip("cl_3", out at);
            Check("görüntü klibi video A izine taşındı (aynı tür): " + at.Id, at.Id == p.TrackA && Clip43(p, "cl_3").StartMs == 4500);
            G43Undo(p);
            Check("TEK Ctrl+Z iz değişimini geri aldı", p.S.Document.ToJson() == before);

            // binerse en yakın boş yere oturur; Shift basılıysa motor reddeder
            r = tl.GetItemBounds("cl_2");   // 1000..4000, sağda cl_3 4500..
            TlDrag(tl, r.X + 40, r.Y + r.Height / 2, r.X + 40 + 120, r.Y + r.Height / 2);   // +1200 ms → binerdi
            Check("üst üste binince en yakın boş yere oturdu: cl_2 start " + Clip43(p, "cl_2").StartMs + " (1500 beklenir: 4500−3000)", Clip43(p, "cl_2").StartMs == 1500);
            G43Undo(p);
            tl.ModifierOverride = Keys.Alt | Keys.Shift;
            rev = p.S.Revision;
            TlDrag(tl, r.X + 40, r.Y + r.Height / 2, r.X + 40 + 120, r.Y + r.Height / 2);
            Check("Shift basılıysa oturtma yok: motor reddeder, belge aynı, durum çubuğunda hata", p.S.Revision == rev && p.Form.StatusText.Length > 0 && Clip43(p, "cl_2").StartMs == 1000);
            tl.ModifierOverride = Keys.Alt;

            // çoklu seçim: Ctrl+tık, tek hareketle ikisi, tek Ctrl+Z
            tl.SelectById(null);
            tl.ModifierOverride = Keys.Control | Keys.Alt;
            Rectangle b2 = tl.GetItemBounds("cl_2"), b4 = tl.GetItemBounds("cl_4");
            TlClick(tl, b2.X + 30, b2.Y + b2.Height / 2);
            TlClick(tl, b4.X + 30, b4.Y + b4.Height / 2);
            Check("Ctrl+tık ile iki öğe seçili (" + string.Join(",", tl.SelectedIds) + ")", tl.SelectedIds.Count == 2 && tl.SelectedIds.Contains("cl_2") && tl.SelectedIds.Contains("cl_4"));
            tl.ModifierOverride = Keys.Alt;
            rev = p.S.Revision;
            b2 = tl.GetItemBounds("cl_2");
            TlDrag(tl, b2.X + 30, b2.Y + b2.Height / 2, b2.X + 30 + 50, b2.Y + b2.Height / 2);
            Check("çoklu taşıma: iki klip birlikte +500 ms (cl_2 " + Clip43(p, "cl_2").StartMs + ", cl_4 " + Clip43(p, "cl_4").StartMs + ")", Clip43(p, "cl_2").StartMs == 1500 && Clip43(p, "cl_4").StartMs == 1000);
            Check("çoklu taşıma TEK geri al adımı (revision +1)", p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z ikisini birden geri aldı", p.S.Document.ToJson() == before);

            // kombo: seçili ikiliyi grupla, birini taşı → ikisi birlikte; kombodan çıkar
            tl.SelectByIds(new[] { "cl_2", "tx_1" });
            Check("Kombo yap → groupItems ('Kombo 1')", tl.GroupSelected() && p.S.Document.Groups.Count == 1 && p.S.Document.Groups[0].Label == "Kombo 1");
            b2 = tl.GetItemBounds("cl_2");
            tl.SelectById(null);
            TlDrag(tl, b2.X + 30, b2.Y + b2.Height / 2, b2.X + 30 + 30, b2.Y + b2.Height / 2);
            Check("gruplu öğe taşınınca grup birlikte gitti: cl_2 " + Clip43(p, "cl_2").StartMs + ", tx_1 " + p.S.Document.FindText("tx_1").StartMs,
                Clip43(p, "cl_2").StartMs == 1300 && p.S.Document.FindText("tx_1").StartMs == 1800);
            G43Undo(p);
            Check("TEK Ctrl+Z grup taşımasını geri aldı (grup duruyor)", Clip43(p, "cl_2").StartMs == 1000 && p.S.Document.FindText("tx_1").StartMs == 1500 && p.S.Document.Groups.Count == 1);
            tl.SelectById("cl_2");
            Check("Kombodan çıkar → ungroup", tl.UngroupSelected() && p.S.Document.Groups.Count == 0);
            Check("bilerek-boz: grupsuz seçimde 'Kombodan çıkar' hata verir", !tl.UngroupSelected());
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 5) kes (S), sil (Del), kopyala (Ctrl+D)

        private static void G43SplitDeleteDuplicate(G43Project p)
        {
            Section("G43/5) Kes (S), sil (Del), kopyala (Ctrl+D)");
            TimelineView tl = p.Tl;
            G43Reset(p);
            string before = p.S.Document.ToJson();

            // S (forma bağlı kısayol, zaman çizgisi odakta değil): seçili klip kafadan bölünür
            p.Form.Player.Seek(60);   // 2000 ms
            Pump(() => p.Form.Transport.PlayheadMs == 2000, 2000);
            tl.SelectById("cl_2");
            p.Form.AddMediaButton.Focus();   // odak zaman çizgisinde DEĞİL: forma bağlı kısayol yolu sınanır
            Pump(() => !tl.ContainsFocus, 500);
            long rev = p.S.Revision;
            InvokeCmdKey(p.Form, Keys.S);
            Pump(() => p.S.Revision > rev, 1000);
            Check("S → seçili cl_2 kafada (2000 ms) iki parçaya bölündü: " + End43(p, "cl_2") + " | yeni klip " + (p.S.Document.FindClip("cl_5") != null ? "cl_5" : "yok"),
                End43(p, "cl_2") == 2000 && p.S.Document.FindClip("cl_5") != null && Clip43(p, "cl_5").StartMs == 2000 && End43(p, "cl_5") == 4000 && p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z bölmeyi geri aldı", p.S.Document.ToJson() == before);

            // seçim yok → kafa altındaki EN ÜST klip (ses izi)
            tl.SelectById(null);
            InvokeCmdKey(p.Form, Keys.S);
            Pump(() => false, 60);
            Check("seçim yokken S: kafa altındaki en üst klip (ses klibi cl_4) bölündü", End43(p, "cl_4") == 2000 && p.S.Document.FindClip("cl_5") != null);
            G43Undo(p);

            // Araç şeridi 'Böl' düğmesi aynı yoldan
            tl.SelectById("cl_1");
            rev = p.S.Revision;
            p.Form.SplitButton.PerformClick();
            Pump(() => p.S.Revision > rev, 1000);
            Check("araç şeridi Böl düğmesi: cl_1 bölündü", End43(p, "cl_1") == 2000);
            G43Undo(p);

            // bilerek-boz: kafa klibin içinde değil → mesaj, belge aynı
            tl.SelectById("cl_3");   // 4500..7500; kafa 2000
            rev = p.S.Revision;
            tl.SplitSelectedAtPlayhead();
            Check("bilerek-boz: kafa seçili klibin dışında → bölünmez, anlaşılır mesaj ('" + Shorten(p.Form.StatusText) + "')", p.S.Revision == rev && p.Form.StatusText.Contains("içinde değil"));

            // Del: iki öğe birlikte, tek adım
            tl.SelectByIds(new[] { "cl_4", "fx_2" });
            rev = p.S.Revision;
            TlKey(tl, Keys.Delete);
            Check("Del: seçili iki öğe (cl_4, fx_2) silindi, TEK adım", p.S.Document.FindClip("cl_4") == null && p.S.Document.FindItem("fx_2") == null && p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z ikisini birden geri getirdi", p.S.Document.ToJson() == before);

            // Ctrl+D: klip hemen sağdaki ilk boş yere çoğalır
            tl.SelectById("cl_3");
            TlKey(tl, Keys.D, true);
            ClipItem dup = p.S.Document.FindClip("cl_5");
            Check("Ctrl+D: görüntü klibi kopyası bitişine (7500), aynı medya ve süre (" + (dup != null ? dup.StartMs + "/" + dup.DurationMs : "yok") + ")",
                dup != null && dup.StartMs == 7500 && dup.DurationMs == 3000 && dup.Media == "md_3");
            G43Undo(p);
            tl.SelectById("tx_1");
            TlKey(tl, Keys.D, true);
            TextItem tdup = p.S.Document.FindText("tx_2");
            Check("Ctrl+D: yazı kopyası bitişine (3500)", tdup != null && tdup.StartMs == 3500 && tdup.Text == p.S.Document.FindText("tx_1").Text);
            G43Undo(p);
            tl.SelectById("fx_1");
            TlKey(tl, Keys.D, true);
            Check("Ctrl+D: efekt kopyası eklendi (eski davranış)", p.S.Document.EffectsTrack.Items.Count == 3);
            G43Undo(p);
            Check("bilerek-boz: seçim yokken Ctrl+D hiçbir şey eklemez", NoSelectionDuplicate(p));
            G43Reset(p);
        }

        private static bool NoSelectionDuplicate(G43Project p)
        {
            p.Tl.SelectById(null);
            string j = p.S.Document.ToJson();
            TlKey(p.Tl, Keys.D, true);
            return p.S.Document.ToJson() == j;
        }

        private static string Shorten(string s) { return s != null && s.Length > 70 ? s.Substring(0, 70) + "…" : s; }

        // ---------------------------------------------------------------- 6) dikdörtgen seçim

        private static void G43Selection(G43Project p)
        {
            Section("G43/6) Seçim: tıkla, Ctrl+tık, boş yerde dikdörtgen");
            TimelineView tl = p.Tl;
            G43Reset(p);
            Rectangle c1 = tl.GetItemBounds("cl_1");
            TlClick(tl, c1.X + 30, c1.Y + c1.Height / 2);
            Check("tıkla → tek seçim (cl_1); SelectedItemId yalnız efekt için dolu → null", tl.SelectedIds.Count == 1 && tl.SelectedIds[0] == "cl_1" && tl.SelectedItemId == null);
            Rectangle f1 = tl.GetItemBounds("fx_1");
            TlClick(tl, f1.X + 30, f1.Y + 5);
            Check("efekte tıkla → SelectedItemId = fx_1 (eski davranış)", tl.SelectedItemId == "fx_1");

            // boş yerden (tüm satırların altı) yukarı çapraz dikdörtgen: bütün satırları kapsar
            Rectangle top = tl.GetTrackHeaderBounds(p.TrackText);
            int yStart = Math.Max(tl.GetTrackHeaderBounds(p.TrackA).Bottom, tl.GetTrackHeaderBounds(p.TrackAudio).Bottom) + 8;   // ses izi en altta (G43-b)
            int xFrom = tl.XAtMs(9000), xTo = tl.XAtMs(200);
            TlDrag(tl, xFrom, yStart, xTo, top.Y + 3);
            Check("boş yerde sürükle → dikdörtgenin değdiği 7 öğe seçildi (bulunan " + tl.SelectedIds.Count + ")", tl.SelectedIds.Count == 7);

            // yalnız iki video izini kapsayan küçük dikdörtgen
            TlClick(tl, tl.XAtMs(9000), yStart);   // boş tık: seçimi bırakır
            Check("boş yere tıklayınca seçim kalktı", tl.SelectedIds.Count == 0);
            Rectangle b1 = tl.GetItemBounds("cl_1"), b2 = tl.GetItemBounds("cl_2");
            TlDrag(tl, tl.XAtMs(4300), b1.Bottom + 2, tl.XAtMs(3500), b2.Y + 4);   // 4,3 sn: iki klibin de sağında, boş
            Check("dar dikdörtgen yalnız cl_1 ve cl_2'yi seçti (" + string.Join(",", tl.SelectedIds) + ")", tl.SelectedIds.Count == 2 && tl.SelectedIds.Contains("cl_1") && tl.SelectedIds.Contains("cl_2"));
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 7) keyframe elmasları

        private static void G43Diamonds(G43Project p)
        {
            Section("G43/7) Keyframe elmasları: tıkla = kafa, sürükle = anahtarı taşı, Del = sil");
            TimelineView tl = p.Tl;
            G43Reset(p);
            tl.SelectById("cl_2");
            string before = p.S.Document.ToJson();
            Point d = tl.GetDiamondCenter("cl_2", 600);
            Check("elmas x = XAtMs(1000+600) (bulunan " + d.X + ", beklenen " + tl.XAtMs(1600) + ")", Math.Abs(d.X - tl.XAtMs(1600)) <= 1);

            TlClick(tl, d.X, d.Y);
            Pump(() => p.Form.Transport.PlayheadMs == 1600, 2000);
            Check("elmasa tık → oynatma kafası o anahtara (" + p.Form.Transport.PlayheadMs + " = 1600)", p.Form.Transport.PlayheadMs == 1600);

            long rev = p.S.Revision;
            TlDrag(tl, d.X, d.Y, d.X + 20, d.Y);   // +200 ms
            ClipItem c2 = Clip43(p, "cl_2");
            var kx = c2.Animations["transform.x"];
            var ks = c2.Animations["transform.scale"];
            Check("elmas +20 px: aynı ms'deki İKİ yolun anahtarı da 600→800 (x: " + string.Join(",", kx.Select(k => k.TMs)) + "; scale: " + string.Join(",", ks.Select(k => k.TMs)) + ")",
                kx.Any(k => k.TMs == 800) && !kx.Any(k => k.TMs == 600) && ks.Count == 1 && ks[0].TMs == 800);
            Check("değer ve eğri aynı (x=0.7/smooth, scale=1.2), TEK komut grubu", kx.First(k => k.TMs == 800).V == 0.7 && kx.First(k => k.TMs == 800).Ease == "smooth" && ks[0].V == 1.2 && p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z elmas taşımayı geri aldı", p.S.Document.ToJson() == before);

            // bilerek-boz: başka anahtarın üstüne bırakmak reddedilir
            tl.SelectById("cl_2");
            d = tl.GetDiamondCenter("cl_2", 600);
            rev = p.S.Revision;
            TlDrag(tl, d.X, d.Y, d.X + 60, d.Y);   // 1200'deki anahtarın üstüne
            Check("bilerek-boz: elması başka bir anahtarın üstüne bırakmak reddedilir (belge aynı, durum çubuğunda hata)", p.S.Revision == rev && p.Form.StatusText.Contains("zaten"));

            // Del: elmas seçiliyken yalnız anahtarlar silinir, klip kalır
            tl.SelectById("cl_2");
            d = tl.GetDiamondCenter("cl_2", 600);
            TlClick(tl, d.X, d.Y);
            TlKey(tl, Keys.Delete);
            c2 = Clip43(p, "cl_2");
            Check("Del: seçili elmasın (600 ms) iki yoldaki anahtarı silindi, klip yerinde", c2 != null && c2.Animations["transform.x"].All(k => k.TMs != 600) && !c2.Animations.ContainsKey("transform.scale"));
            G43Undo(p);
            Check("TEK Ctrl+Z anahtarları geri getirdi", p.S.Document.ToJson() == before);

            // kamera anahtarı: cetvelin altındaki ince satır
            Point cam = tl.GetDiamondCenter("camera", 800);
            Check("kamera anahtarı en üstte ince satırda (y " + cam.Y + " < ilk iz satırı " + tl.GetTrackHeaderBounds(p.TrackText).Y + ")", cam.Y < tl.GetTrackHeaderBounds(p.TrackText).Y && cam.Y >= tl.HeaderHeight);
            TlDrag(tl, cam.X, cam.Y, cam.X + 50, cam.Y);
            Check("kamera anahtarı 800→1300 taşındı", p.S.Document.Camera.Animations["zoom"][0].TMs == 1300 && p.S.Document.Camera.Animations["zoom"][0].V == 1.4);
            G43Undo(p);
            Check("TEK Ctrl+Z kamera anahtarını geri aldı", p.S.Document.Camera.Animations["zoom"][0].TMs == 800);
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 8) iz başlıkları

        private static void G43TrackHeaders(G43Project p)
        {
            Section("G43/8) İz başlığı: Sessiz, Solo, sürükleyerek sıralama, Sil");
            TimelineView tl = p.Tl;
            G43Reset(p);
            string before = p.S.Document.ToJson();

            Rectangle mute = tl.GetTrackButtonBounds(p.TrackAudio, "mute");
            Check("ses izinin başlığında Sessiz ve Solo düğmesi var; yazı izinde yok", !mute.IsEmpty && !tl.GetTrackButtonBounds(p.TrackAudio, "solo").IsEmpty && tl.GetTrackButtonBounds(p.TrackText, "mute").IsEmpty);
            long rev = p.S.Revision;
            TlClick(tl, MidOf(mute).X, MidOf(mute).Y);
            Check("Sessiz'e gerçek tık → setTrack muted:true (TEK komut)", p.S.Document.FindTrack(p.TrackAudio).Muted && p.S.Revision == rev + 1);
            G43Undo(p);
            Check("Ctrl+Z → Sessiz geri alındı", !p.S.Document.FindTrack(p.TrackAudio).Muted);
            Rectangle solo = tl.GetTrackButtonBounds(p.TrackAudio, "solo");
            TlClick(tl, MidOf(solo).X, MidOf(solo).Y);
            Check("Solo'ya tık → solo:true", p.S.Document.FindTrack(p.TrackAudio).Solo);
            G43Undo(p);

            // sürükleyip sıralama: en üstteki yazı izini en alta indir
            Rectangle hdrText = tl.GetTrackHeaderBounds(p.TrackText);
            Rectangle hdrBottom = tl.GetTrackHeaderBounds(p.TrackA);
            rev = p.S.Revision;
            TlDrag(tl, 30, hdrText.Y + hdrText.Height / 2, 30, hdrBottom.Bottom - 3);
            Check("yazı izi başlığını en alta sürükle → moveTrack (iz listesinde 0. sıra), TEK adım", p.S.Document.Tracks[0].Id == p.TrackText && p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z sırayı geri aldı", p.S.Document.ToJson() == before);

            // boş iz: Sil düğmesi; dolu izde yok
            Must43(p.S.Execute("addTrack", new JObject { ["kind"] = "audio" }), "addTrack");
            Pump(() => false, 60);
            string empty = p.S.Document.Tracks.Last().Id;
            Rectangle del = tl.GetTrackButtonBounds(empty, "delete");
            Check("boş izde 'Sil' düğmesi var, dolu izde yok", !del.IsEmpty && tl.GetTrackButtonBounds(p.TrackAudio, "delete").IsEmpty);
            TlClick(tl, MidOf(del).X, MidOf(del).Y);
            Check("Sil'e tık → removeTrack: boş iz silindi", p.S.Document.FindTrack(empty) == null);
            Check("bilerek-boz: dolu izi silme isteği reddedilir (hata + belge aynı)", !tl.RemoveTrack(p.TrackAudio) && p.S.Document.FindTrack(p.TrackAudio) != null && p.Form.StatusText.Contains("boş değil"));
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 9) medya ekle + Explorer bırakma

        private static void G43AddMedia(G43Project p)
        {
            Section("G43/9) Medya ekle ve Explorer'dan bırakma");
            TimelineView tl = p.Tl;
            G43Reset(p);
            string before = p.S.Document.ToJson();
            int clips = p.S.Document.Tracks.Sum(t => t.Clips.Count);

            // Explorer benzetimi: görsel + müzik, video A satırına, 5 sn'ye bırak → ardışık dizilir
            Rectangle rowA = tl.GetTrackHeaderBounds(p.TrackA);
            var sw = Stopwatch.StartNew();
            long rev = p.S.Revision;
            TlDropFiles(tl, new[] { p.Png, p.Wav }, tl.XAtMs(5000), rowA.Y + 10);
            Pump(() => p.S.Document.Tracks.Sum(t => t.Clips.Count) == clips + 2, 8000);
            long ms = sw.ElapsedMilliseconds;
            ClipItem imgClip = p.S.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.IsImage && c.Id != "cl_3");
            ClipItem wavClip = p.S.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.Id != "cl_4" && p.S.Document.FindMedia(c.Media).Kind == MediaRef.AudioKind);
            Check("Explorer bırakma: 2 klip eklendi (" + (p.S.Document.Tracks.Sum(t => t.Clips.Count) - clips) + "), " + ms + " ms", p.S.Document.Tracks.Sum(t => t.Clips.Count) == clips + 2);
            Track it;
            if (imgClip != null) p.S.Document.FindClip(imgClip.Id, out it); else it = null;
            // G96-C: A katmanında 5000 dolu → görsel, zamanı kaymadan A'nın HEMEN ÜSTÜNDE yeni video katmanına konur
            Check("görsel bırakılan ana (5000 ms), dolu A katmanının hemen üstündeki yeni katmana kondu", imgClip != null && imgClip.StartMs == 5000 && it != null && it.Kind == ProjectDocument.VideoKind && it.Clips.Count == 1 && p.S.Document.Tracks.IndexOf(it) == p.S.Document.Tracks.FindIndex(t => t.Id == p.TrackA) + 1);
            Check("müzik görselin bittiği yere ardışık (8000 ms), ses izinde (video izine konamaz)", wavClip != null && wavClip.StartMs == 8000);
            Check("görsel/ses KOPYALANMADI: medya yolu özgün dosya", p.S.Document.MediaPool.Any(m => m.Path == p.Png) && p.S.Document.MediaPool.Any(m => m.Path == p.Wav));
            Check("her dosya TEK Batch (revision +2) ve ≤ 1 sn/dosya", p.S.Revision == rev + 2 && ms <= 2000);
            G43Undo(p);
            G43Undo(p);
            Check("iki Ctrl+Z ile ikisi de (medya havuzu dahil) geri geldi", p.S.Document.ToJson() == before);

            // bilerek-boz: desteklenmeyen tür
            string docx = Path.Combine(_dir, "g43_notlar.docx");
            File.WriteAllText(docx, "deneme");
            rev = p.S.Revision;
            TlDropFiles(tl, new[] { docx }, tl.XAtMs(5000), rowA.Y + 10);
            Pump(() => false, 300);
            Check("bilerek-boz: .docx bırakmak eklemez; durum çubuğunda desteklenen uzantılar ('" + Shorten(p.Form.StatusText) + "')",
                p.S.Revision == rev && p.Form.StatusText.Contains(".mp4") && p.Form.StatusText.Contains(".png") && p.Form.StatusText.Contains(".mp3"));

            // Medya ekle düğmesinin yolu: oynatma kafasına, hangi ize → aynı türde boş en üst iz
            Check("araç şeridinde Medya ekle düğmesi var (birincil değil)", p.Form.AddMediaButton.Enabled && p.Form.AddMediaButton.Kind != MyProject.UI.Controls.ButtonKind.Primary);
            p.Form.Player.Seek(30);   // 1000 ms
            Pump(() => p.Form.Transport.PlayheadMs == 1000, 2000);
            Task t1 = p.Form.AddMediaFilesAsync(new[] { p.Png }, p.Form.Transport.PlayheadMs, null);
            Pump(() => t1.IsCompleted, 5000);
            ClipItem added = p.S.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.IsImage && c.Id != "cl_3");
            Track at = null;
            if (added != null) p.S.Document.FindClip(added.Id, out at);
            // kafada (1000..4000) video A (0–4) ve B (1–4) dolu: görsel için boş video izi yok → YENİ iz
            Check("kafada (1 sn) mevcut iki video izi de dolu → görsel için YENİ video izi açıldı (" + (at != null ? at.Id : "yok") + ")",
                added != null && added.StartMs == 1000 && at.Id != p.TrackA && at.Id != p.TrackB && at.Kind == "video");
            G43Undo(p);
            Check("TEK Ctrl+Z (yeni iz dahil) geri aldı", p.S.Document.ToJson() == before);

            // ikinci VİDEO: bugünkü içe aktarma yolu (çalışma kopyası) + addMedia/addClip, ilk video "Video aç" gibi kalır
            string src = Path.Combine(_dir, "yatay_src.mp4");
            Task t2 = p.Form.AddMediaFilesAsync(new[] { src }, 4200, null);
            Pump(() => t2.IsCompleted, 30000);
            ClipItem vid = p.S.Document.Tracks.SelectMany(t => t.Clips).LastOrDefault(c => p.S.Document.FindMedia(c.Media).Kind == MediaRef.VideoKind && c.Id != "cl_1" && c.Id != "cl_2");
            Check("ikinci video içe aktarıldı ve 4200 ms'ye klip olarak kondu (" + (vid != null ? vid.Id + "@" + vid.StartMs : "yok") + ")", vid != null && vid.StartMs == 4200);
            Check("video medyasında hasAudio bilgisi yazıldı", vid != null && p.S.Document.FindMedia(vid.Media).HasAudio == true);
            G43Undo(p);
            Check("TEK Ctrl+Z ekleneni (medya dahil) geri aldı", p.S.Document.ToJson() == before);
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 10) başarım

        private static void G43Perf(G43Project p)
        {
            Section("G43/11) Başarım: 4 iz × 15 öğe (60 öğe) + küçük resimler");
            // büyük belge ayrı bir oturumda kurulur (hızlı), sonra forma verilir
            var big = new EditorSession(ProjectDocument.CreateEmpty(p.VideoA.Fps), Effects, null, 3);
            Must43(big.Execute("setMedia", new JObject { ["path"] = p.VideoA.Path, ["fps"] = p.VideoA.Fps.ToString(), ["durationMs"] = p.VideoA.DurationMs, ["width"] = p.VideoA.Width, ["height"] = p.VideoA.Height }), "setMedia");
            Must43(big.Execute("addMedia", new JObject { ["path"] = p.Wav, ["kind"] = "audio", ["durationMs"] = 4000 }), "wav");
            Must43(big.Execute("addMedia", new JObject { ["path"] = p.Png, ["kind"] = "image", ["width"] = 320, ["height"] = 200 }), "png");
            string vTrack = big.Execute("addTrack", new JObject { ["kind"] = "video" }).CreatedIds[0];
            string aTrack = big.Execute("addTrack", new JObject { ["kind"] = "audio" }).CreatedIds[0];
            for (int i = 0; i < 15; i++)
            {
                Must43(big.Execute("addClip", new JObject { ["media"] = "md_3", ["track"] = vTrack, ["startMs"] = i * 400, ["durationMs"] = 380 }), "img");
                Must43(big.Execute("addClip", new JObject { ["media"] = "md_2", ["track"] = aTrack, ["startMs"] = i * 400, ["inMs"] = 0, ["outMs"] = 380 }), "aud");
                Must43(big.Execute("addText", new JObject { ["text"] = "Yazı " + i, ["startMs"] = i * 400, ["durationMs"] = 380 }), "txt");
                Must43(big.Execute(Add("shake", i * 250)), "fx");
            }
            p.S.ReplaceDocument(big.Document, "g43-perf");
            p.Tl.PixelsPerSecond = 200;
            p.Tl.ScrollMs = 0;
            p.Tl.SelectByIds(new[] { "cl_2", "tx_3", "fx_4" });
            Pump(() => !p.Tl.StripsLoading, 20000);
            int items = p.S.Document.Tracks.Sum(t => t.Clips.Count + t.Items.Count + t.Texts.Count);
            p.Tl.Refresh();
            var sw = Stopwatch.StartNew();
            const int runs = 50;
            for (int i = 0; i < runs; i++) p.Tl.Refresh();
            double avg = sw.Elapsed.TotalMilliseconds / runs;
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            string text = items + " öğe (+ küçük resimler), ortalama tam çizim " + avg.ToString("0.0", CultureInfo.InvariantCulture) + " ms (hedef ≤ 16)";
            if (strict) Check(text, avg <= 16);
            else Console.WriteLine("  " + (avg <= 16 ? "BİLGİ" : "UYARI") + "  " + text + " — VFX_PERF_STRICT=1 değil, kapı değil");
            Check("60 öğe yerleşti (4 iz × 15 öğe; bulunan " + items + " öğe)", items >= 60);
            p.Tl.SelectById(null);
        }
    }
}
