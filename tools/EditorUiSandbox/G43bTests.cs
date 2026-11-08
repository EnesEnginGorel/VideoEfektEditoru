using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    // G43-b: öğrencinin fare denemesinden 7 düzeltme. Tıklamalar GERÇEK fare yolundan (düğmelerde G42Click, zaman çizgisinde pencere mesajı),
    // tuşlar ProcessCmdKey yolundan; her hareket TEK Ctrl+Z ile geri gelir.
    internal static partial class Program
    {
        private static int Delta43(Color a, Color b) { return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B); }

        private static void G43bAll(G43Project p)
        {
            Section("G43-b) Düzeltme turu");
            ShortcutMap.SettingsPathOverride = Path.Combine(_dir, "shortcuts.json");
            try { File.Delete(ShortcutMap.SettingsPath); } catch (IOException) { }
            try
            {
                G43bStrip(p);
                G43bDelete(p);
                G43bDetach(p);
                G43bAudioBottom(p);
                G43bShortcuts(p);
                G43bFaintDiamonds(p);
                G43bTrimAnimation(p);
                G43bTrackNames(p);
                G43bScreens(p);
            }
            finally
            {
                string err;
                p.Form.Shortcuts.ResetAll();
                p.Form.Shortcuts.Save(out err);   // dosya kalmasın: sonraki formlar varsayılanla açılsın
            }
        }

        // ---------------------------------------------------------------- 1) düzenleme şeridi oynatıcının altında

        private static void G43bStrip(G43Project p)
        {
            Section("G43b/1) Araçlar oynatma satırında (G43-c'de ayrı şeritten taşındı), yazılı/simgeli düğmeler");
            EditorForm f = p.Form;
            G43Reset(p);
            var inTransport = f.Transport.ToolSlot.Controls.OfType<EditStripButton>().ToList();
            Check("araç yuvasında düğmeler var: " + string.Join(" · ", inTransport.Select(b => b.AccessibleName)),
                new[] { "Böl", "Sil", "Medya ekle", "Keyframe ekle / kaldır" }.All(w => inTransport.Any(b => b.AccessibleName == w)));
            Check("üst araç çubuğunda araç düğmesi yok", !f.Toolbar.Controls.Cast<Control>().SelectMany(Descendants43).OfType<EditStripButton>().Any());
            Check("birincil düğme sayısı artmadı: araç düğmelerinin hiçbiri birincil değil", inTransport.All(b => b.Kind != ButtonKind.Primary) && f.AudioButton.Kind != ButtonKind.Primary);
            var tip = (ToolTip)typeof(EditorForm).GetField("_toolTip", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(f);
            Check("ipuçlarında kısayol yazıyor: Böl → 'S', Sil → 'Del'", tip.GetToolTip(f.SplitButton).Contains("(S, Ctrl+B)") && tip.GetToolTip(f.DeleteButton).Contains("(Del)") && tip.GetToolTip(f.AddMediaButton).Contains("Ctrl+I"));

            // gerçek tık: Ses paneli açılıp kapanır, düğme basılı görünür
            bool real = G42Click(f.AudioButton);
            Check("Ses düğmesi paneli açtı" + (real ? " [gerçek fare]" : ""), Pump(() => f.MixerPanel.Visible, 1000) && f.AudioButton.Checked);
            G42Click(f.AudioButton);
            Check("ikinci tık paneli kapattı", Pump(() => !f.MixerPanel.Visible, 1000) && !f.AudioButton.Checked);
            Check("bilerek-boz: Ses düğmesi birincil renkte değil (Kind Secondary)", f.AudioButton.Kind == ButtonKind.Secondary);

            // Sığdır artık zaman çizgisinin yakınlaştırma çubuğunda (gerçek tık)
            p.Tl.PixelsPerSecond = 400;
            G42Click(f.FitButton);
            Check("Sığdır (yakınlaştırma çubuğunda) tıkı projeye sığdırdı (400 → " + p.Tl.PixelsPerSecond.ToString("0") + " px/sn)", p.Tl.PixelsPerSecond < 400);
            p.Tl.PixelsPerSecond = 100;
            p.Tl.ScrollMs = 0;
        }

        private static IEnumerable<Control> Descendants43(Control c)
        {
            yield return c;
            foreach (Control ch in c.Controls) foreach (Control d in Descendants43(ch)) yield return d;
        }

        // ---------------------------------------------------------------- 2) Sil, dalgalı sil

        private static void G43bDelete(G43Project p)
        {
            Section("G43b/2) Sil, dalgalı sil");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            G43Reset(p);
            string before = p.S.Document.ToJson();

            // Sil düğmesi (gerçek tık)
            tl.SelectById("tx_1");
            long rev = p.S.Revision;
            G42Click(f.DeleteButton);
            Check("Sil düğmesi seçili yazıyı sildi (TEK adım)", p.S.Document.FindText("tx_1") == null && p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z geri getirdi", p.S.Document.ToJson() == before);
            tl.SelectById(null);
            G42Click(f.DeleteButton);
            Check("bilerek-boz: seçim yokken Sil hiçbir şey silmez ve durum çubuğu açıklar (" + f.StatusText + ")", p.S.Document.ToJson() == before && f.StatusText.Contains("seçin"));

            // Del = Sil; Shift+Del = dalgalı sil. cl_2 (1000–4000) silinir; aynı izdeki görsel cl_3 (4500–7500) 3000 ms sola kayar → 1500
            tl.SelectById("cl_2");
            InvokeCmdKey(f, Keys.Delete);
            Check("Del: cl_2 silindi, cl_3 yerinde (4500) — dalgasız silme boşluk bırakır", p.S.Document.FindClip("cl_2") == null && Clip43(p, "cl_3").StartMs == 4500);
            G43Undo(p);

            tl.SelectById("cl_2");
            rev = p.S.Revision;
            InvokeCmdKey(f, Keys.Shift | Keys.Delete);
            Check("Shift+Del (dalgalı sil): cl_2 silindi ve cl_3 sağdan boşluk kadar sola kaydı (4500 → " + (p.S.Document.FindClip("cl_3") == null ? "yok" : Clip43(p, "cl_3").StartMs.ToString()) + ")",
                p.S.Document.FindClip("cl_2") == null && Clip43(p, "cl_3").StartMs == 1500);
            Check("dalgalı sil = TEK geri al adımı", p.S.Revision == rev + 1);
            Check("başka izdeki cl_1 / cl_4 yerinde", Clip43(p, "cl_1").StartMs == 0 && Clip43(p, "cl_4").StartMs == 500);
            G43Undo(p);
            Check("TEK Ctrl+Z: cl_2 geri, cl_3 4500'de", p.S.Document.ToJson() == before);

            // sağ tık menüsündeki yol (aynı iş): çoklu seçimde bile tek Batch
            tl.SelectByIds(new[] { "cl_2", "cl_3" });
            rev = p.S.Revision;
            tl.RippleDeleteSelection();
            Check("iki bitişik-olmayan öğe dalgalı silinir; kaydırılacak öğe kalmadı, belge tutarlı", p.S.Document.FindClip("cl_2") == null && p.S.Document.FindClip("cl_3") == null && p.S.Revision == rev + 1);
            G43Undo(p);

            // efekt izinde: fx_1 (1000..) silinince fx_2 geriye kayar
            EffectItem fx1 = p.S.Document.FindItem("fx_1"), fx2 = p.S.Document.FindItem("fx_2");
            long fx2Start = fx2.StartMs;
            long expectedShift = Math.Max(0, Math.Min(fx1.StartMs + fx1.Envelope.TotalMs, fx2Start) - fx1.StartMs);   // silinenin fx_2'den ÖNCEKİ kısmı
            tl.SelectById("fx_1");
            InvokeCmdKey(f, Keys.Shift | Keys.Delete);
            EffectItem fx2After = p.S.Document.FindItem("fx_2");
            Check("efektte dalgalı sil: fx_1 gitti, fx_2 " + fx2Start + " → " + (fx2After == null ? "yok" : fx2After.StartMs.ToString()) + " (beklenen " + (fx2Start - expectedShift) + ")",
                p.S.Document.FindItem("fx_1") == null && fx2After != null && fx2After.StartMs == fx2Start - expectedShift);
            G43Undo(p);

            // Sağ tık menüsü: Sesi ayır yalnız video kliplerinde; Dalgalı sil menüde
            Check("bilerek-boz: seçimsiz Shift+Del hiçbir şey yapmaz", RunNoSelectionRipple(p));
            G43Reset(p);
        }

        private static bool RunNoSelectionRipple(G43Project p)
        {
            p.Tl.SelectById(null);
            string before = p.S.Document.ToJson();
            InvokeCmdKey(p.Form, Keys.Shift | Keys.Delete);
            return p.S.Document.ToJson() == before;
        }

        // ---------------------------------------------------------------- 3) Sesi ayır

        private static void G43bDetach(G43Project p)
        {
            Section("G43b/3) Sesi ayır (video klibinden ses klibi)");
            TimelineView tl = p.Tl;
            G43Reset(p);
            string before = p.S.Document.ToJson();
            int audioTracks = p.S.Document.Tracks.Count(t => t.Kind == ProjectDocument.AudioKind);
            long rev = p.S.Revision;
            Check("hazırlık: cl_2 sesi olan bir video klibi", p.S.Document.FindMedia(Clip43(p, "cl_2").Media).HasAudio == true);
            bool ok = tl.DetachAudio("cl_2");
            ClipItem v = Clip43(p, "cl_2");
            Track at = null;
            ClipItem audio = p.S.Document.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind).SelectMany(t => t.Clips)
                .FirstOrDefault(c => c.Media == v.Media && c.Id != "cl_4");
            if (audio != null) p.S.Document.FindClip(audio.Id, out at);
            Check("ses klibi oluştu: aynı medya + aynı aralık (" + (audio == null ? "yok" : audio.InMs + ".." + audio.OutMs) + ") + aynı startMs (" + (audio == null ? "-" : audio.StartMs.ToString()) + ")",
                ok && audio != null && audio.InMs == v.InMs && audio.OutMs == v.OutMs && audio.StartMs == v.StartMs && audio.Speed == v.Speed);
            Check("cl_4 (0,5–4,5 sn) ile çakıştığı için YENİ ses izine kondu", at != null && at.Id != p.TrackAudio && p.S.Document.Tracks.Count(t => t.Kind == ProjectDocument.AudioKind) == audioTracks + 1);
            Check("video klibinin ses düzeyi 0", v.Volume == 0.0);
            Check("TEK geri al adımı (iz + klip + ses düzeyi)", p.S.Revision == rev + 1);
            Rectangle hdrA = tl.GetTrackHeaderBounds(p.TrackA), hdrNew = at == null ? Rectangle.Empty : tl.GetTrackHeaderBounds(at.Id);
            Check("yeni ses izi görüntü izlerinin ALTINDA görünür", !hdrNew.IsEmpty && hdrNew.Y > hdrA.Bottom);
            G43Undo(p);
            Check("TEK Ctrl+Z: ses klibi ve yeni iz gitti, video sesi geri", p.S.Document.ToJson() == before);

            // bilerek-boz: görsel klibinde ayrılacak ses yok
            string bad = p.S.Document.ToJson();
            Check("bilerek-boz: görüntü klibinde 'sesi ayır' reddedilir, belge aynı", !tl.DetachAudio("cl_3") && p.S.Document.ToJson() == bad && p.Form.StatusText.Contains("VİDEO"));
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 4) ses izleri en altta

        private static void G43bAudioBottom(G43Project p)
        {
            Section("G43b/4) Ses izleri ekranda en altta, ayırıcı çizgiyle");
            TimelineView tl = p.Tl;
            G43Reset(p);
            string before = p.S.Document.ToJson();
            Rectangle a = tl.GetTrackHeaderBounds(p.TrackA), au = tl.GetTrackHeaderBounds(p.TrackAudio), tx = tl.GetTrackHeaderBounds(p.TrackText);
            Check("belgede ses izi 3. sırada olsa da ekranda video A'nın da altında (ses y " + au.Y + " ≥ A alt " + a.Bottom + " + ayırıcı " + tl.SectionGapHeight + ")",
                au.Y >= a.Bottom + tl.SectionGapHeight);
            Check("yazı izi en üstte kaldı", tx.Y < a.Y);

            // yeni ses izi ses bölümünün EN ALTINA gelir
            Must43(p.S.Execute("addTrack", new JObject { ["kind"] = "audio" }), "addTrack audio");
            Pump(() => false, 60);
            string second = p.S.Document.Tracks.Last().Id;
            Rectangle sec = tl.GetTrackHeaderBounds(second);
            Check("yeni ses izi en altta: ilk ses izinin altında (y " + sec.Y + " > " + au.Y + ")", sec.Y > au.Y && sec.Y >= a.Bottom);

            // ses izi başlığını ses bölümünde aşağı sürükle → moveTrack (yalnız ses izleri arasında)
            Rectangle hdr1 = tl.GetTrackHeaderBounds(p.TrackAudio);
            long rev = p.S.Revision;
            TlDrag(tl, 30, hdr1.Y + hdr1.Height / 2, 30, sec.Bottom - 3);
            var audioOrder = p.S.Document.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind).Select(t => t.Id).ToList();
            Check("ses izini ses bölümünde alta sürükle → ses izleri yer değiştirdi (" + string.Join(",", audioOrder) + "), TEK adım", audioOrder[0] == second && audioOrder[1] == p.TrackAudio && p.S.Revision == rev + 1);
            G43Undo(p);

            // bilerek-boz: ses izi görüntü izlerinin üstüne sürüklenemez
            rev = p.S.Revision;
            string beforeDrag = p.S.Document.ToJson();
            Rectangle h1 = tl.GetTrackHeaderBounds(p.TrackAudio);
            TlDrag(tl, 30, h1.Y + h1.Height / 2, 30, tx.Y + 3);
            Check("bilerek-boz: ses izini yazı izinin üstüne sürüklemek hareket ettirmez (görüntü bölümüne geçemez)", p.S.Revision == rev && p.S.Document.ToJson() == beforeDrag);
            // görüntü izi de ses bölümüne geçemez
            Rectangle hb = tl.GetTrackHeaderBounds(p.TrackB), hsec = tl.GetTrackHeaderBounds(second);
            TlDrag(tl, 30, hb.Y + hb.Height / 2, 30, hsec.Bottom - 3);
            Check("bilerek-boz: video izini en alta sürükleyince ses izlerinin altına GEÇMEZ (video B hâlâ ses izinin üstünde)",
                tl.GetTrackHeaderBounds(p.TrackB).Y < tl.GetTrackHeaderBounds(p.TrackAudio).Y);
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 5) kısayollar

        private static void G43bShortcuts(G43Project p)
        {
            Section("G43b/5) Kısayollar: varsayılanlar, Q/W, değiştirme + shortcuts.json, çakışma, varsayılana dön");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            ShortcutMap map = f.Shortcuts;
            G43Reset(p);
            string before = p.S.Document.ToJson();
            string path = ShortcutMap.SettingsPath;

            Check("varsayılanlar: S ve Ctrl+B = böl, Del = sil, Shift+Del = dalgalı sil, Q/W = kırp, Ctrl+G = kombo, Boşluk = oynat",
                map.Resolve(Keys.S) == "split" && map.Resolve(Keys.Control | Keys.B) == "split" && map.Resolve(Keys.Delete) == "delete" && map.Resolve(Keys.Shift | Keys.Delete) == "rippleDelete"
                && map.Resolve(Keys.Q) == "trimStart" && map.Resolve(Keys.W) == "trimEnd" && map.Resolve(Keys.Control | Keys.G) == "group" && map.Resolve(Keys.Space) == "playPause"
                && map.Resolve(Keys.Shift | Keys.Z) == "fit" && map.Resolve(Keys.Control | Keys.I) == "addMedia" && map.Resolve(Keys.M) == "addMarker" && map.Resolve(Keys.Shift | Keys.Right) == "stepSecondForward");
            Check("dosya yok: kullanıcı dosyası yazılmadı (yalnız varsayılandan farklılar yazılır)", !File.Exists(path));

            // Ctrl+B ve S
            p.Form.Player.Seek(60);   // 2000 ms
            Pump(() => p.Form.Transport.PlayheadMs == 2000, 2000);
            tl.SelectById("cl_2");
            long rev = p.S.Revision;
            InvokeCmdKey(f, Keys.Control | Keys.B);
            Check("Ctrl+B (ikinci varsayılan) cl_2'yi kafada böldü", End43(p, "cl_2") == 2000 && p.S.Document.FindClip("cl_5") != null && p.S.Revision == rev + 1);
            G43Undo(p);

            // Q: baştan kafaya kadar kırp; W: kafadan sona kadar
            tl.SelectById("cl_2");   // 1000..4000, kafa 2000
            rev = p.S.Revision;
            InvokeCmdKey(f, Keys.Q);
            ClipItem c2 = Clip43(p, "cl_2");
            Check("Q: cl_2 başı kafaya kadar kırpıldı (start " + c2.StartMs + ", in " + c2.InMs + ", bitiş " + End43(p, "cl_2") + ") ve sağ kenar yerinde", c2.StartMs == 2000 && c2.InMs == 1000 && End43(p, "cl_2") == 4000 && p.S.Revision == rev + 1);
            G43Undo(p);
            rev = p.S.Revision;
            InvokeCmdKey(f, Keys.W);
            c2 = Clip43(p, "cl_2");
            Check("W: cl_2 sonu kafadan itibaren kırpıldı (bitiş " + End43(p, "cl_2") + ", in " + c2.InMs + ", out " + c2.OutMs + ") ve baş yerinde", End43(p, "cl_2") == 2000 && c2.StartMs == 1000 && c2.InMs == 0 && p.S.Revision == rev + 1);
            G43Undo(p);
            Check("Q/W TEK Ctrl+Z ile geri", p.S.Document.ToJson() == before);
            tl.SelectById("cl_1");   // 0..4000 ama kafa 2000'de: kırpılır; kafayı klibin DIŞINA al → mesaj
            p.Form.Player.Seek(150);   // 5000 ms
            Pump(() => p.Form.Transport.PlayheadMs == 5000, 2000);
            tl.SelectById("cl_2");
            string b2 = p.S.Document.ToJson();
            InvokeCmdKey(f, Keys.Q);
            Check("bilerek-boz: kafa öğenin dışındayken Q hiçbir şey kırpmaz, anlaşılır mesaj (" + f.StatusText + ")", p.S.Document.ToJson() == b2 && f.StatusText.Contains("içinde değil"));
            p.Form.Player.Seek(60);
            Pump(() => p.Form.Transport.PlayheadMs == 2000, 2000);

            // kısayolu değiştir: "Kısayollar…" diyaloğu, tuşa basarak atama
            using (var dlg = new ShortcutsDialog(map))
            {
                dlg.BeginCapture("split");
                Check("'Değiştir' → tuş bekleniyor (eylem split)", dlg.CapturingAction == "split" && dlg.ChangeButtonOf("split").Text.Contains("Tuşa"));
                InvokeCmdKey(dlg, Keys.X);   // gerçek yol: diyaloğun ProcessCmdKey'i tuşu yakalar
                Check("X atandı: diyalog 'Böl' satırında X yazıyor (" + dlg.KeysTextOf("split") + ")", dlg.KeysTextOf("split") == "X" && map.Resolve(Keys.X) == "split");
                Check("shortcuts.json yazıldı; yalnız FARKLI eylem + schemaVersion var", File.Exists(path) && JObject.Parse(File.ReadAllText(path))["schemaVersion"] != null
                    && JObject.Parse(File.ReadAllText(path))["shortcuts"].Count() == 1 && (string)JObject.Parse(File.ReadAllText(path))["shortcuts"]["split"][0] == "X");

                tl.SelectById("cl_2");
                rev = p.S.Revision;
                InvokeCmdKey(f, Keys.X);
                Check("YENİ tuşla (X) Böl çalıştı", p.S.Revision == rev + 1 && End43(p, "cl_2") == 2000);
                G43Undo(p);
                rev = p.S.Revision;
                InvokeCmdKey(f, Keys.S);
                InvokeCmdKey(f, Keys.Control | Keys.B);
                Check("bilerek-boz: eski tuşlar (S, Ctrl+B) artık bölmez", p.S.Revision == rev);

                // çakışma: Sil'e X ver → "X zaten 'Böl' için; değiştirilsin mi?"
                dlg.BeginCapture("delete");
                InvokeCmdKey(dlg, Keys.X);
                Check("çakışma uyarısı: " + dlg.ConflictText, dlg.ConflictText != null && dlg.ConflictText.Contains("X zaten 'Böl' için; değiştirilsin mi?") && map.Resolve(Keys.X) == "split");
                Check("uyarı açıkken Evet/Hayır düğmeleri görünür", dlg.ConflictPending && dlg.ConflictYesButton != null && dlg.ConflictNoButton != null);
                dlg.ConfirmConflict(false);
                Check("bilerek-boz: Vazgeç → hiçbir şey değişmedi (X hâlâ Böl, Del hâlâ Sil)", map.Resolve(Keys.X) == "split" && map.Resolve(Keys.Delete) == "delete");
                dlg.BeginCapture("delete");
                InvokeCmdKey(dlg, Keys.X);
                dlg.ConfirmConflict(true);
                Check("Evet → X artık Sil'in; Böl'ün tuşu kalmadı (—)", map.Resolve(Keys.X) == "delete" && dlg.KeysTextOf("split") == "—" && map.KeysOf("split").Count == 0);
                tl.SelectById("cl_3");
                InvokeCmdKey(f, Keys.X);
                Check("X ile Sil çalıştı (cl_3 silindi)", p.S.Document.FindClip("cl_3") == null);
                G43Undo(p);

                // sabit tuş reddedilir
                dlg.BeginCapture("duplicate");
                InvokeCmdKey(dlg, Keys.Control | Keys.S);
                Check("bilerek-boz: Ctrl+S (uygulamanın sabit kısayolu) atanamaz: " + dlg.MessageText, dlg.MessageText.Contains("sabit") && map.Resolve(Keys.Control | Keys.S) == null);
                InvokeCmdKey(dlg, Keys.Escape);
                Check("Esc yakalamayı bıraktı", dlg.CapturingAction == null);

                // Varsayılana dön
                dlg.ResetAll();
                Check("Varsayılana dön: S yine böler, dosya silindi", map.Resolve(Keys.S) == "split" && map.Resolve(Keys.X) == null && !File.Exists(path));
            }

            // dosyadan yükleme
            string err;
            map.Assign("trimStart", Keys.Control | Keys.Shift | Keys.K, true, out ShortcutAction cf);
            Check("Assign: Ctrl+Shift+K → trimStart", map.Resolve(Keys.Control | Keys.Shift | Keys.K) == "trimStart" && map.Save(out err));
            ShortcutMap loaded = ShortcutMap.Load();
            Check("dosyadan yükleme: özel tuş kalıcı, ötekiler varsayılan", loaded.Resolve(Keys.Control | Keys.Shift | Keys.K) == "trimStart" && loaded.Resolve(Keys.Q) == null && loaded.Resolve(Keys.W) == "trimEnd" && loaded.LoadWarning == null);
            File.WriteAllText(path, "{ bozuk json");
            ShortcutMap broken = ShortcutMap.Load();
            Check("bilerek-boz: bozuk dosya uygulamayı düşürmez → varsayılanlar + anlaşılır uyarı (" + broken.LoadWarning + ")", broken.Resolve(Keys.S) == "split" && broken.LoadWarning != null && broken.LoadWarning.Contains("okunamadı"));
            map.ResetAll();
            map.Save(out err);

            // yazı kutusu odaktayken tek harf kısayolu çalışmaz
            tl.SelectById("cl_2");
            var box = new TextBox { Left = 5, Top = 5, Width = 100 };
            f.Controls.Add(box);
            box.BringToFront();
            box.Focus();
            Pump(() => box.Focused, 1000);
            rev = p.S.Revision;
            InvokeCmdKey(f, Keys.S);
            Check("yazı kutusu odaktayken S bölmez (harf yazıya gider)", p.S.Revision == rev);
            f.Controls.Remove(box);
            box.Dispose();
            tl.Focus();
            InvokeCmdKey(f, Keys.S);
            Check("kutu gidince S yine çalışır", p.S.Revision == rev + 1);
            G43Undo(p);

            // Esc: seçimi bırak; Ctrl+G/Ctrl+Shift+G: kombo
            tl.SelectByIds(new[] { "cl_1", "tx_1" });
            InvokeCmdKey(f, Keys.Control | Keys.G);
            Check("Ctrl+G seçili öğeleri komboladı", p.S.Document.GroupOf("cl_1") != null);
            InvokeCmdKey(f, Keys.Control | Keys.Shift | Keys.G);
            Check("Ctrl+Shift+G kombodan çıkardı", p.S.Document.GroupOf("cl_1") == null);
            InvokeCmdKey(f, Keys.Escape);
            Check("Esc seçimi bıraktı", tl.SelectedIds.Count == 0);
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 6) soluk elmaslar + ipucu

        private static void G43bFaintDiamonds(G43Project p)
        {
            Section("G43b/6) Anahtarı olan her öğede soluk elmas; anahtarsız seçili öğede ipucu");
            TimelineView tl = p.Tl;
            G43Reset(p);
            Must43(p.S.Execute("setKeyframe", new JObject { ["id"] = "tx_1", ["path"] = "transform.x", ["tMs"] = 800, ["v"] = 0.4 }), "kf tx");
            Pump(() => false, 120);
            tl.SelectById(null);
            Point d = tl.GetDiamondCenter("tx_1", 800);
            Point noKeys = tl.GetDiamondCenter("tx_1", 300);   // aynı çubukta anahtarsız an
            using (var bmp = new Bitmap(tl.Width, tl.Height))
            {
                tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                int onKey = Delta43(bmp.GetPixel(d.X, d.Y), bmp.GetPixel(noKeys.X, noKeys.Y));
                Check("seçili DEĞİLKEN tx_1'in anahtarı soluk elmas olarak görünür (elmas merkezi ile boş çubuk farkı " + onKey + ")", onKey > 20);
            }
            tl.SelectById("tx_1");
            Pump(() => false, 60);
            using (var bmp = new Bitmap(tl.Width, tl.Height))
            {
                tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                Check("seçiliyken elmas hâlâ görünür (tam renk)", Delta43(bmp.GetPixel(d.X, d.Y), bmp.GetPixel(noKeys.X, noKeys.Y)) > 20);
            }
            // seçili değilken elmasa basmak elmas seçmez (düzenleme yalnız seçili öğede): çubuğa basmak öğeyi seçer
            tl.SelectById(null);
            TlClick(tl, d.X, d.Y);
            Check("soluk elmas düzenlenmez: üstüne tıklamak öğeyi seçer, anahtarı değil", tl.SelectedIds.Count == 1 && tl.SelectedIds[0] == "tx_1" && tl.SelectedKeyframes.Count == 0);

            // ipucu: anahtarsız tek seçili öğede görünür
            tl.SelectById("cl_1");
            Check("anahtarı olmayan seçili öğede 'Keyframe yok' ipucu görünür", tl.KeyframeHintVisible);
            // G43-c3: ipucu yalnız seçili öğenin kendi şeridinde, kendi izinin sınırları içinde
            Rectangle hint = tl.KeyframeHintBounds, bar = tl.GetItemBounds("cl_1"), hdr1 = tl.GetTrackHeaderBounds(p.TrackA);
            Check("G43-c3: ipucu cl_1'in KENDİ çubuğunun içinde ve izinin dikey sınırını aşmıyor (ipucu " + hint + ", çubuk " + bar + ")",
                !hint.IsEmpty && bar.Contains(hint) && hint.Top >= hdr1.Top && hint.Bottom <= hdr1.Bottom);
            Check("G43-c3: yeni metin (kısayol K + denetçideki ◆)", TimelineView.KeyframeHintTextForTest.Contains("(K)") && TimelineView.KeyframeHintTextForTest.Contains("denetçideki ◆") && !TimelineView.KeyframeHintTextForTest.Contains("yakında"));
            tl.SelectById(null);
            Check("bilerek-boz: seçili öğe yokken ipucu alanı boş (çizilmez)", tl.KeyframeHintBounds.IsEmpty);
            tl.SelectById("tx_1");
            Check("anahtarı olan seçili öğede ipucu yok", !tl.KeyframeHintVisible);
            tl.SelectById(null);
            Check("bilerek-boz: seçim yokken ipucu yok", !tl.KeyframeHintVisible);
            tl.SelectByIds(new[] { "cl_1", "fx_2" });
            Check("bilerek-boz: çoklu seçimde ipucu yok", !tl.KeyframeHintVisible);
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 7) baş kırpmada animasyon içerikle kalır

        private static void G43bTrimAnimation(G43Project p)
        {
            Section("G43b/7) Baş kırpmada anahtarlar içerikle birlikte kalır");
            TimelineView tl = p.Tl;
            G43Reset(p);
            string before = p.S.Document.ToJson();
            ClipItem c = Clip43(p, "cl_2");   // 1000..4000, transform.x: 0:0,3 · 600:0,7(smooth) · 1200:0,5
            double valAt2000 = Animatable.ValueAt(c, "transform.x", 1000);   // zaman çizgisi 2000 ms
            long rev = p.S.Revision;
            DragLeftEdge(p, "cl_2", 50);   // +50 px = +500 ms
            c = Clip43(p, "cl_2");
            var keys = c.Animations["transform.x"];
            string ks = string.Join(" ", keys.Select(k => k.TMs + ":" + k.V.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));
            Check("sol kenar +500 ms: klip start 1500, in 500 (start " + c.StartMs + ", in " + c.InMs + ")", c.StartMs == 1500 && c.InMs == 500);
            Check("anahtarlar içerikle kaldı: eski 600/1200 → 100/700 ve başa sınır anahtarı (" + ks + ")", keys.Count == 3 && keys[0].TMs == 0 && keys[1].TMs == 100 && keys[2].TMs == 700 && Math.Abs(keys[1].V - 0.7) < 1e-9);
            Check("içerik senkron: zaman çizgisi 2000 ms'deki animasyon değeri kırpmadan ÖNCEKİ ile aynı (" + Animatable.ValueAt(c, "transform.x", 500).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ")",
                Math.Abs(Animatable.ValueAt(c, "transform.x", 500) - valAt2000) < 1e-6);
            Check("baş kırpma hâlâ TEK geri al adımı", p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z: klip ve anahtarlar eski haline", p.S.Document.ToJson() == before);

            // bilerek-boz: bayrak yokken (eski komut yolu) anahtarlar kayMAZ
            CommandResult r = p.S.ExecuteBatch(JArray.Parse("[{\"command\":\"trimClip\",\"args\":{\"id\":\"cl_2\",\"inMs\":500}},{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_2\",\"startMs\":1500}}]"));
            var oldKeys = Clip43(p, "cl_2").Animations["transform.x"];
            Check("bilerek-boz: keepContentAnimation yokken eski davranış — anahtarlar yerinde (0/600/1200) ve içerik KAYAR", r.Ok && oldKeys.Select(k => k.TMs).SequenceEqual(new long[] { 0, 600, 1200 })
                && Math.Abs(Animatable.ValueAt(Clip43(p, "cl_2"), "transform.x", 500) - valAt2000) > 0.01);
            G43Reset(p);

            // sola uzatma: anahtarlar +Δ
            DragLeftEdge(p, "cl_2", 50);
            Pump(() => false, 30);
            Rectangle r2 = p.Tl.GetItemBounds("cl_2");
            TlDrag(tl, r2.Left + 2, r2.Y + r2.Height / 2, r2.Left + 2 - 50, r2.Y + r2.Height / 2);
            c = Clip43(p, "cl_2");
            Check("kırpıp sonra sola geri uzat: anahtarlar yine içerikle uyumlu (orijinal 0/600/1200 ± yuvarlama: " + string.Join(" ", c.Animations["transform.x"].Select(k => k.TMs)) + ")",
                c.StartMs == 1000 && c.InMs == 0 && Math.Abs(Animatable.ValueAt(c, "transform.x", 1000) - valAt2000) < 0.02);
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 8) okunur iz adları

        private static void G43bTrackNames(G43Project p)
        {
            Section("G43b/8) İz adları okunur: Video 1 / Müzik 1 / Yazı 1 / Efektler + küçük gri dosya adı");
            TimelineView tl = p.Tl;
            G43Reset(p);
            Track tA = p.S.Document.FindTrack(p.TrackA), tB = p.S.Document.FindTrack(p.TrackB), tAu = p.S.Document.FindTrack(p.TrackAudio), tT = p.S.Document.FindTrack(p.TrackText);
            Check("adlar türe göre sıra numarasıyla: " + tl.TrackName(tA) + ", " + tl.TrackName(tB) + ", " + tl.TrackName(tAu) + ", " + tl.TrackName(tT) + ", " + tl.TrackName(p.S.Document.EffectsTrack),
                tl.TrackName(tA) == "Video 1" && tl.TrackName(tB) == "Video 2" && tl.TrackName(tAu) == "Müzik 1" && tl.TrackName(tT) == "Yazı 1" && tl.TrackName(p.S.Document.EffectsTrack) == "Efektler");
            string fileA = tl.TrackSubtitle(tA), fileAu = tl.TrackSubtitle(tAu);
            Check("altındaki küçük gri yazı = dosya adı (video: " + fileA + ", müzik: " + fileAu + ")", fileA != null && fileA.Contains(".") && fileAu == Path.GetFileName(p.Wav));
            Check("yazı izinde alt yazı = metnin başı; efekt izinde yok", (tl.TrackSubtitle(tT) ?? "").StartsWith("Merhaba") && tl.TrackSubtitle(p.S.Document.EffectsTrack) == null);
            MethodInfo tip = typeof(TimelineView).GetMethod("TrackTip", BindingFlags.Instance | BindingFlags.NonPublic);
            string tipText = (string)tip.Invoke(tl, new object[] { tB });
            Check("ipucunda okunur ad + tam dosya adı + iz kimliği (" + p.TrackB + ")", tipText.Contains("Video 2") && tipText.Contains(p.TrackB) && tipText.Contains(tl.TrackSubtitle(tB)));
            Must43(p.S.Execute("addTrack", new JObject { ["kind"] = "video" }), "addTrack video");
            Pump(() => false, 60);
            string third = p.S.Document.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).Last().Id;
            Check("yeni video izi 'Video 3' (boş izde alt yazı yok)", tl.TrackName(p.S.Document.FindTrack(third)) == "Video 3" && tl.TrackSubtitle(p.S.Document.FindTrack(third)) == null);
            Check("bilerek-boz: ad dosya adı DEĞİL (karma ad başlığa sızmıyor)", !tl.TrackName(tA).Contains(Path.GetExtension(fileA)));
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 9) ekran görüntüleri

        private static void G43bScreens(G43Project p)
        {
            Section("G43b/9) Ekran görüntüleri: şerit, ses bölümü, soluk elmaslar, kırpılmış klip");
            TimelineView tl = p.Tl;
            G43Reset(p);
            Must43(p.S.Execute("addTrack", new JObject { ["kind"] = "audio" }), "ikinci ses izi");
            Must43(p.S.Execute("setKeyframe", new JObject { ["id"] = "tx_1", ["path"] = "transform.x", ["tMs"] = 800, ["v"] = 0.4 }), "kf tx");
            tl.SelectById("cl_2");
            Pump(() => false, 150);
            foreach (bool light in new[] { false, true })
            {
                MyProject.UI.UiTheme.SetTheme(light ? MyProject.UI.ThemeKind.Light : MyProject.UI.ThemeKind.Dark);
                Pump(() => false, 200);
                string suffix = light ? "light" : "dark";
                string png = Path.Combine(_dir, "screen_g43b_" + suffix + ".png");
                string how;
                try { how = SandboxShared.ScreenCapture.Capture(p.Form, png, Application.DoEvents); }
                catch (System.ComponentModel.Win32Exception ex) { how = "alınamadı: " + ex.Message; }
                Console.WriteLine("    screen_g43b_" + suffix + ".png (" + how + ") → " + png);
                Check("screen_g43b_" + suffix + ".png yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
                using (var bmp = new Bitmap(tl.Width, tl.Height))
                {
                    tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                    string tlPng = Path.Combine(_dir, "g43b_timeline_" + suffix + ".png");
                    bmp.Save(tlPng, System.Drawing.Imaging.ImageFormat.Png);
                    Check("g43b_timeline_" + suffix + ".png yazıldı", File.Exists(tlPng));
                }
            }
            // Kısayollar penceresi (kendi çizimi)
            using (var dlg = new ShortcutsDialog(p.Form.Shortcuts))
            {
                dlg.Show(p.Form);
                dlg.BeginCapture("trimStart");
                Pump(() => false, 200);
                foreach (bool light in new[] { false, true })
                {
                    MyProject.UI.UiTheme.SetTheme(light ? MyProject.UI.ThemeKind.Light : MyProject.UI.ThemeKind.Dark);
                    Pump(() => false, 200);
                    using (var bmp = new Bitmap(dlg.Width, dlg.Height))
                    {
                        dlg.DrawToBitmap(bmp, new Rectangle(0, 0, dlg.Width, dlg.Height));
                        string dp = Path.Combine(_dir, "g43b_shortcuts_" + (light ? "light" : "dark") + ".png");
                        bmp.Save(dp, System.Drawing.Imaging.ImageFormat.Png);
                        Check("g43b_shortcuts_" + (light ? "light" : "dark") + ".png yazıldı", File.Exists(dp));
                    }
                }
                dlg.Close();
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 150);
            G43Reset(p);
        }
    }
}
