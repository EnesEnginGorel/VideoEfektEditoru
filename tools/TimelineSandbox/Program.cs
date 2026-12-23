using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Editor;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace TimelineSandbox
{
    /// <summary>
    /// Test alt sınıfı: korumalı fare/klavye/tekerlek olaylarını doğrudan çağırır (gerçek imleç YOK);
    /// Alt/Ctrl/Shift durumunu da gerçek klavye yerine <see cref="Mods"/> verir.
    /// </summary>
    internal sealed class TestTimeline : TimelineView
    {
        public Keys Mods;
        protected override Keys CurrentModifiers { get { return Mods; } }

        public void Down(int x, int y, int clicks = 1, MouseButtons b = MouseButtons.Left) { OnMouseDown(new MouseEventArgs(b, clicks, x, y, 0)); }
        public void Move(int x, int y) { OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, x, y, 0)); }
        public void Up(int x, int y) { OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0)); }
        public void Wheel(int x, int y, int delta) { OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, x, y, delta)); }
        public void Key(Keys k) { OnKeyDown(new KeyEventArgs(k)); }

        /// <summary>Çubuğun ortasından başlayıp (dx, dy) kadar sürükleyip bırakır.</summary>
        public void DragBar(string id, int dx, int dy, int grabX = 20)
        {
            Rectangle r = GetItemBounds(id);
            int x = r.X + grabX, y = r.Y + r.Height / 2;
            Down(x, y);
            Move(x + dx / 2, y + dy / 2);
            Move(x + dx, y + dy);
            Up(x + dx, y + dy);
        }

        /// <summary>Sağ kenar tutamağından (kenara 3 px kala) dx kadar sürükleyip bırakır.</summary>
        public void DragRightEdge(string id, int dx)
        {
            Rectangle r = GetItemBounds(id);
            int x = r.Right - 3, y = r.Y + r.Height / 2;
            Down(x, y);
            Move(x + dx / 2, y);
            Move(x + dx, y);
            Up(x + dx, y);
        }
    }

    internal static partial class Program
    {
        private static int _failed;
        private static int _passed;
        private static string _dir;
        private static readonly IEffectSource Effects = new BuiltInEffectSource();

        /// <summary>Bir test dünyası: oturum (her komut 5 sn sonra → geri al birleşmez) + ekran dışı form + zaman çizgisi.</summary>
        private sealed class World : IDisposable
        {
            public EditorSession Session;
            public Form Form;
            public TestTimeline Timeline;
            public long Playhead = 9000;
            public long LastSeek = -1;
            public List<string> Errors = new List<string>();
            public List<string> Infos = new List<string>();
            private DateTime _now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            public World(int width = 1000, int height = 300)
            {
                Session = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, () => { _now = _now.AddSeconds(5); return _now; }, 1);
                Must(Session.Execute("setMedia", new JObject
                {
                    ["path"] = @"C:\sahte\video.mp4", ["fps"] = "30/1", ["durationMs"] = 12000, ["width"] = 1920, ["height"] = 1080
                }));
                Timeline = new TestTimeline { Dock = DockStyle.Fill };
                Form = new Form { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), ClientSize = new Size(width, height) };
                Form.Controls.Add(Timeline);
                Form.Show();
                Timeline.Attach(Session, Effects, () => Playhead, ms => LastSeek = ms);
                Timeline.StatusChanged += (t, err) => { if (err) Errors.Add(t); else Infos.Add(t); };
                Session.Changed += (s, e) => Timeline.RefreshFromDocument();
                Application.DoEvents();
            }

            public void Dispose() { Form.Dispose(); }

            /// <summary>shake@1000 (1000 ms), flash@1000 (500 ms), wave@3000 (1000 ms).</summary>
            public void AddThree()
            {
                Must(Session.Execute("addEffect", Fx("shake", 1000, 100, 300, 600)));
                Must(Session.Execute("addEffect", Fx("flash", 1000, 50, 0, 450)));
                Must(Session.Execute("addEffect", Fx("wave", 3000, 100, 700, 200)));
                Application.DoEvents();
            }

            /// <summary>Gerçek bir video dosyasını medya yapar ve küçük resim şeridi + dalga formu yüklenene kadar (en çok 30 sn) bekler.</summary>
            public bool SetRealMedia(string path, int durationMs = StripVideoMs)
            {
                bool loaded = false;
                EventHandler h = (s, e) => loaded = true;
                Timeline.StripsLoaded += h;
                Must(Session.Execute("setMedia", new JObject
                {
                    ["path"] = path, ["fps"] = "30/1", ["durationMs"] = durationMs, ["width"] = 640, ["height"] = 360
                }));
                var sw = Stopwatch.StartNew();
                while (!loaded && sw.ElapsedMilliseconds < 30000) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                Timeline.StripsLoaded -= h;
                Application.DoEvents();
                return loaded;
            }

            public List<string> Order() { return Session.Document.EffectsTrack.Items.Select(i => i.Id).ToList(); }
            public EffectItem Item(string id) { return Session.Document.FindItem(id); }
        }

        private static JObject Fx(string effect, long start, int attack, int hold, int decay, string curve = "exp")
        {
            return new JObject
            {
                ["effect"] = effect, ["startMs"] = start,
                ["envelope"] = new JObject { ["attackMs"] = attack, ["holdMs"] = hold, ["decayMs"] = decay, ["curve"] = curve }
            };
        }

        private static void Must(CommandResult r)
        {
            if (!r.Ok) throw new InvalidOperationException("Komut başarısız: " + string.Join("; ", r.Errors.Select(e => e.Message)));
        }

        private static void Section(string title) { Console.WriteLine(); Console.WriteLine(title); }

        private static int _sabotageChecks;   // G39: adı "bilerek-boz:" ile başlayan kontroller

        private static void Check(string name, bool ok)
        {
            if (name.StartsWith("bilerek-boz:", StringComparison.Ordinal)) _sabotageChecks++;
            if (ok) _passed++; else _failed++;
            Console.WriteLine("  " + (ok ? "GEÇTİ" : "KALDI") + "  " + name);
        }

        [STAThread]
        private static int Main()
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            Console.OutputEncoding = new UTF8Encoding(false);
            // İşlenmemiş istisna modal pencere açıp check.ps1'i kilitlemesin: konsola yaz, çıkış kodu 1
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Console.WriteLine("KALDI  işlenmemiş istisna: " + e.ExceptionObject); Environment.Exit(1); };
            Application.EnableVisualStyles();
            _dir = Path.Combine(Path.GetTempPath(), "TimelineSandbox");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            // SetTheme ayarı KAYDEDER (iki temada PNG): kullanıcının gerçek ayar dosyasına dokunulmasın
            MyProject.UI.Settings.UserSettings.PathOverride = Path.Combine(_dir, "settings.json");
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Console.WriteLine("Çalışma klasörü: " + _dir);
            // Şerit önbelleği kullanıcının media klasörüne değil test klasörüne yazılsın
            MediaStrips.CacheDirectory = Path.Combine(_dir, "strips_cache");

            try
            {
                Test1Mapping();
                Test2Layout();
                Test3Move();
                Test4Resize();
                Test5Reorder();
                Test6Snap();
                Test7Keys();
                Test8Zoom();
                Test9SelectionSync();
                Test10Drop();
                Test11Error();
                Test12Images();
                Test13Perf();
                Test14FitAndName();
                Test15Playhead();
                Test16Strips();
                Test17CorruptStrips();
                RunG96Tests();
            }
            catch (Exception ex)
            {
                Console.WriteLine("KALDI (beklenmeyen hata): " + ex);
                _failed++;
            }

            Console.WriteLine();
            Console.WriteLine("bilerek-boz kontrolü: " + _sabotageChecks + " koştu");
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _passed + ")"); return 0; }
            Console.WriteLine(_failed + " KONTROL KALDI (" + _passed + " geçti)");
            return 1;
        }

        // ---------------------------------------------------------------- 1) piksel ↔ zaman

        private static void Test1Mapping()
        {
            Section("1) XAtMs / MsAtX gidiş-dönüş");
            using (var w = new World())
            {
                foreach (long scroll in new long[] { 0, 2000 })
                {
                    w.Timeline.PixelsPerSecond = 100;
                    w.Timeline.ScrollMs = scroll;
                    bool pxExact = new[] { 0, 1, 137, 500, 999 }.All(x => w.Timeline.XAtMs(w.Timeline.MsAtX(x)) == x);
                    Check("ScrollMs=" + scroll + ", 100 px/sn: x → ms → x tam aynı", pxExact);
                    // 100 px/sn'de 1 piksel = 10 ms: ms → x → ms en çok yarım piksel (5 ms) kayar
                    long worst = new long[] { 0, 1234, 5000, 9999 }.Max(ms => Math.Abs(w.Timeline.MsAtX(w.Timeline.XAtMs(ms + scroll)) - (ms + scroll)));
                    Check("ScrollMs=" + scroll + ", 100 px/sn: ms → x → ms ≤ 5 ms (en kötü " + worst + ")", worst <= 5);
                }
                w.Timeline.PixelsPerSecond = 1000;
                w.Timeline.ScrollMs = 2000;
                long worst1000 = new long[] { 2000, 2345, 2999 }.Max(ms => Math.Abs(w.Timeline.MsAtX(w.Timeline.XAtMs(ms)) - ms));
                Check("1000 px/sn (1 px = 1 ms): ms → x → ms ±1 ms (en kötü " + worst1000 + ")", worst1000 <= 1);
            }
        }

        // ---------------------------------------------------------------- 2) yerleşim

        private static void Test2Layout()
        {
            Section("2) 3 öğe (ikisi biniyor) → 2 alt satır, çubuk genişliği = zarf toplamı × px/sn");
            using (var w = new World())
            {
                w.AddThree();
                w.Timeline.PixelsPerSecond = 100;
                Check("LaneCount = 2: yalnız binen iki efekt ayrı satırda (bulunan " + w.Timeline.LaneCount + ")", w.Timeline.LaneCount == 2);
                int[] expected = { 100, 50, 100 };
                for (int i = 0; i < 3; i++)
                {
                    Rectangle r = w.Timeline.GetItemBounds("fx_" + (i + 1));
                    Check("fx_" + (i + 1) + " genişliği " + expected[i] + " px ±1 (bulunan " + r.Width + ")", Math.Abs(r.Width - expected[i]) <= 1);
                }
                Check("sonra uygulanan (fx_2) üst alt satırda, fx_1'e binmiyor",
                    w.Timeline.GetItemBounds("fx_2").Bottom <= w.Timeline.GetItemBounds("fx_1").Top);
                Check("kimseye binmeyen fx_3, fx_1 ile aynı satırda", w.Timeline.GetItemBounds("fx_3").Top == w.Timeline.GetItemBounds("fx_1").Top);
                Check("fx_3 başlangıcı x = 300 px", w.Timeline.GetItemBounds("fx_3").X == w.Timeline.XAtMs(3000));
            }
        }

        // ---------------------------------------------------------------- 3) yatay sürükleme

        private static void Test3Move()
        {
            Section("3) Çubuğu 50 px sağa sürükle → +500 ms, TEK komut, Geri Al");
            using (var w = new World())
            {
                w.AddThree();
                w.Timeline.Mods = Keys.Alt; // yapışma kapalı: sonuç kesin
                long rev = w.Session.Revision;
                long before = w.Item("fx_1").StartMs;
                w.Timeline.DragBar("fx_1", 50, 0);
                long delta = w.Item("fx_1").StartMs - before;
                Check("startMs +500 ±10 (bulunan " + delta + ")", Math.Abs(delta - 500) <= 10);
                Check("tek komut: revision +1 (bulunan +" + (w.Session.Revision - rev) + ")", w.Session.Revision == rev + 1);
                Check("sürükleme sırasında komut gitmedi (Down+Move sonrası revision aynı)", MoveOnlyKeepsRevision(w));
                w.Session.Undo();
                Check("Geri Al → eski başlangıç (" + w.Item("fx_1").StartMs + ")", w.Item("fx_1").StartMs == before);
            }
        }

        private static bool MoveOnlyKeepsRevision(World w)
        {
            long rev = w.Session.Revision;
            Rectangle r = w.Timeline.GetItemBounds("fx_2");
            w.Timeline.Down(r.X + 10, r.Y + 5);
            w.Timeline.Move(r.X + 40, r.Y + 5);
            bool same = w.Session.Revision == rev;
            w.Timeline.Key(Keys.Escape); // iptal
            w.Timeline.Up(r.X + 40, r.Y + 5);
            return same && w.Session.Revision == rev;
        }

        // ---------------------------------------------------------------- 4) uzatma

        private static void Test4Resize()
        {
            Section("4) Sağ kenarı sürükle → toplam süre değişir, attack/decay sabit");
            using (var w = new World())
            {
                w.AddThree();
                w.Timeline.Mods = Keys.Alt;
                EffectItem it = w.Item("fx_1");
                long total = it.Envelope.TotalMs;
                int attack = it.Envelope.AttackMs, decay = it.Envelope.DecayMs;
                w.Timeline.DragRightEdge("fx_1", 30);
                it = w.Item("fx_1");
                Check("toplam +300 ms ±10 (" + total + " → " + it.Envelope.TotalMs + ")", Math.Abs(it.Envelope.TotalMs - (total + 300)) <= 10);
                Check("attack ve decay değişmedi", it.Envelope.AttackMs == attack && it.Envelope.DecayMs == decay);
                w.Session.Undo();
                w.Timeline.DragRightEdge("fx_1", -900);
                it = w.Item("fx_1");
                Check("çok sola → en kısa = attack+decay = " + (attack + decay) + " (bulunan " + it.Envelope.TotalMs + ", hold " + it.Envelope.HoldMs + ")",
                    it.Envelope.TotalMs == attack + decay && it.Envelope.HoldMs == 0);
            }
        }

        // ---------------------------------------------------------------- 5) sıralama

        private static void Test5Reorder()
        {
            Section("5) Kendi izinin alt satırları arasında dikey sürükleme zincir sırasını DEĞİŞTİRMEZ (G96); yatay kısım tek komut");
            using (var w = new World())
            {
                w.AddThree();
                w.Timeline.Mods = Keys.Alt;
                int laneH = w.Timeline.GetItemBounds("fx_1").Y - w.Timeline.GetItemBounds("fx_2").Y;
                long rev = w.Session.Revision;
                w.Timeline.DragBar("fx_1", 0, -laneH);
                Check("yalnız dikey: belge aynı, sıra [fx_1, fx_2, fx_3]", w.Session.Revision == rev && string.Join(",", w.Order()) == "fx_1,fx_2,fx_3");

                long start = w.Item("fx_3").StartMs;
                w.Timeline.DragBar("fx_3", 50, -laneH);
                Check("yatay+dikey: sıra aynı, başlangıç +500 ±10",
                    string.Join(",", w.Order()) == "fx_1,fx_2,fx_3" && Math.Abs(w.Item("fx_3").StartMs - (start + 500)) <= 10);
                Check("tek komut: revision +1 (bulunan +" + (w.Session.Revision - rev) + ")", w.Session.Revision == rev + 1);
                w.Session.Undo();
                Check("tek Geri Al başlangıcı geri aldı", w.Item("fx_3").StartMs == start);
            }
        }

        // ---------------------------------------------------------------- 6) yapışma

        private static void Test6Snap()
        {
            Section("6) Yapışma (oynatma kafası 2000 ms)");
            using (var w = new World())
            {
                w.AddThree();
                w.Playhead = 2000;
                // flash (fx_2) başlangıcı 1000 → 2050 civarına (5 px ötede) bırakılır: dx = 105 px
                w.Timeline.Mods = Keys.None;
                w.Timeline.DragBar("fx_2", 105, 0);
                Check("yapışma açık: startMs tam 2000 (bulunan " + w.Item("fx_2").StartMs + ")", w.Item("fx_2").StartMs == 2000);
                w.Session.Undo();
                w.Timeline.Mods = Keys.Alt;
                w.Timeline.DragBar("fx_2", 105, 0);
                long s = w.Item("fx_2").StartMs;
                Check("Alt basılı: yapışmaz, 2000 değil (bulunan " + s + ")", s != 2000 && Math.Abs(s - 2050) <= 10);
            }
        }

        // ---------------------------------------------------------------- 7) klavye + işaret

        private static void Test7Keys()
        {
            Section("7) Delete, M, işarete çift tık");
            using (var w = new World())
            {
                w.AddThree();
                Rectangle r = w.Timeline.GetItemBounds("fx_1");
                w.Timeline.Mods = Keys.Alt;
                w.Timeline.Down(r.X + 10, r.Y + 5);
                w.Timeline.Up(r.X + 10, r.Y + 5);
                Check("tıklayınca fx_1 seçildi", w.Timeline.SelectedItemId == "fx_1");
                w.Timeline.Key(Keys.Delete);
                Check("Delete → fx_1 silindi", w.Session.Document.FindItem("fx_1") == null && w.Timeline.LaneCount == 1);
                Check("silinince seçim kalktı", w.Timeline.SelectedItemId == null);
                w.Session.Undo();

                w.Playhead = 1500;
                w.Timeline.Key(Keys.M);
                Marker m = w.Session.Document.Markers.FirstOrDefault();
                Check("M → işaret oynatma kafasında (1500)", m != null && m.AtMs == 1500);
                if (m != null)
                {
                    // G72: çift tık artık ad kutusunu açar; silme kutudaki "İşareti sil" düğmesidir (kutu burada kancayla yanıtlanır)
                    string asked = null;
                    w.Timeline.MarkerDialogOverride = mk => { asked = mk.Id; return new MyProject.UI.Editor.Beats.MarkerNameChoice { Delete = true }; };
                    w.Timeline.Down(w.Timeline.XAtMs(1500), w.Timeline.HeaderHeight - 8, 2);
                    Check("işarete çift tık → ad kutusu → 'İşareti sil' → silindi", asked == m.Id && w.Session.Document.Markers.Count == 0);
                }
            }
        }

        // ---------------------------------------------------------------- 8) yakınlaştırma

        private static void Test8Zoom()
        {
            Section("8) Ctrl+tekerlek yakınlaştırma");
            using (var w = new World())
            {
                w.AddThree();
                w.Timeline.PixelsPerSecond = 100;
                w.Timeline.ScrollMs = 2000;
                w.Timeline.Mods = Keys.Control;
                int mx = 300;
                long under = w.Timeline.MsAtX(mx);
                w.Timeline.Wheel(mx, 50, 120);
                Check("yakınlaşınca PixelsPerSecond ×1.25 (" + w.Timeline.PixelsPerSecond + ")", Math.Abs(w.Timeline.PixelsPerSecond - 125) < 0.001);
                Check("fare altındaki an sabit (" + under + " → " + w.Timeline.MsAtX(mx) + ")", Math.Abs(w.Timeline.MsAtX(mx) - under) <= 1);
                w.Timeline.Wheel(mx, 50, -120);
                Check("uzaklaşınca fare altındaki an yine sabit", Math.Abs(w.Timeline.MsAtX(mx) - under) <= 1);
                w.Timeline.PixelsPerSecond = 5000;
                Check("üst sınır 1000", w.Timeline.PixelsPerSecond == 1000);
                w.Timeline.Wheel(mx, 50, 120);
                Check("üst sınırda yakınlaşma sınırı aşmaz", w.Timeline.PixelsPerSecond == 1000);
                w.Timeline.PixelsPerSecond = 1;
                Check("alt sınır 10", w.Timeline.PixelsPerSecond == 10);
                w.Timeline.Wheel(mx, 50, -120);
                Check("alt sınırda uzaklaşma sınırı aşmaz", w.Timeline.PixelsPerSecond == 10);
            }
        }

        // ---------------------------------------------------------------- 14) sığdırma + video adı (G19)

        private static void Test14FitAndName()
        {
            Section("14) Video adı ve ölçeği videoya sığdırma");
            using (var w = new World())
            {
                w.Timeline.MediaDisplayName = "tatil.mp4";
                Check("MediaDisplayName saklanır", w.Timeline.MediaDisplayName == "tatil.mp4");
                w.Timeline.PixelsPerSecond = 500;
                w.Timeline.ScrollMs = 3000;
                w.Timeline.FitToMedia();
                Application.DoEvents();
                int right = w.Timeline.XAtMs(12000);
                Check("12 sn'lik video sığar: bitiş x=" + right + " ≤ " + w.Timeline.ClientSize.Width + ", başa kaydırıldı (" + w.Timeline.ScrollMs + ")",
                    w.Timeline.ScrollMs == 0 && right <= w.Timeline.ClientSize.Width && right > w.Timeline.ClientSize.Width / 2);
                Check("300 ms'lik efekt ≥ 12 px (ölçek " + w.Timeline.PixelsPerSecond.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " px/sn)",
                    w.Timeline.PixelsPerSecond * 0.3 >= 12);
                Check("çok uzun video: en az 40 px/sn", TimelineView.FitPixelsPerSecond(1000, 600000) == 40);
                Check("çok kısa video: en çok 1000 px/sn", TimelineView.FitPixelsPerSecond(1000, 100) == 1000);
            }
        }

        // ---------------------------------------------------------------- 9) seçim senkronu

        private static void Test9SelectionSync()
        {
            Section("9) EditorForm: zaman çizgisi ↔ liste ↔ parametre paneli seçim senkronu");
            using (var form = NewEditorForm())
            {
                int events = 0;
                form.Timeline.SelectedItemChanged += (s, e) => events++;
                form.EffectList.SelectedItemChanged += (s, e) => events++;
                form.Timeline.SelectById("fx_1");
                Application.DoEvents();
                Check("zaman çizgisinde seç → liste aynı (" + form.EffectList.SelectedItemId + ")", form.EffectList.SelectedItemId == "fx_1");
                Check("parametre paneli de aynı (" + form.Inspector.ItemId + ")", form.Inspector.ItemId == "fx_1");
                Check("olay sayısı ≤ 2 (" + events + ")", events <= 2);
                events = 0;
                form.EffectList.SelectById("fx_2");
                Application.DoEvents();
                Check("listede seç → zaman çizgisi aynı (" + form.Timeline.SelectedItemId + ")", form.Timeline.SelectedItemId == "fx_2");
                Check("olay sayısı ≤ 2 (" + events + ")", events <= 2);
            }
        }

        private static EditorForm NewEditorForm()
        {
            var form = new EditorForm(Effects);
            form.Opacity = 0;
            form.ShowInTaskbar = false;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(0, 0);
            form.Show();
            Must(form.Session.Execute("setMedia", new JObject
            {
                ["path"] = @"C:\sahte\video.mp4", ["fps"] = "30/1", ["durationMs"] = 12000, ["width"] = 1920, ["height"] = 1080
            }));
            Must(form.Session.Execute("addEffect", Fx("shake", 1000, 100, 300, 600)));
            Must(form.Session.Execute("addEffect", Fx("flash", 1000, 50, 0, 450)));
            Must(form.Session.Execute("addEffect", Fx("wave", 3000, 100, 700, 200, "smooth")));
            form.Session.Execute("addMarker", new JObject { ["atMs"] = 2000, ["label"] = "vuruş" });
            Application.DoEvents();
            return form;
        }

        // ---------------------------------------------------------------- 10) dış bırakma

        private static void Test10Drop()
        {
            Section("10) Dışarıdan bırakma → DropRequested → addEffect");
            using (var form = NewEditorForm())
            {
                form.Timeline.PixelsPerSecond = 100;
                form.Timeline.ScrollMs = 0;
                TimelineDropEventArgs got = null;
                form.Timeline.DropRequested += (s, e) => got = e;
                int count = form.Session.Document.EffectsTrack.Items.Count;
                int x = form.Timeline.XAtMs(2500);
                int y = form.Timeline.HeaderHeight + form.Timeline.LaneHeight * 1 + 5; // 2. satır
                Drop(form.Timeline, new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = "vignette", Title = "Vinyet" }, x, y);
                Check("DropRequested geldi, AtMs = 2500 (bulunan " + (got != null ? got.AtMs.ToString() : "yok") + ")", got != null && got.AtMs == 2500);
                Func<int> total = () => form.Session.Document.Tracks.Sum(t => t.Items.Count);   // G96: dolu yere bırakılan efekt yeni katman açar, ilk ize bakmak yetmez
                Check("addEffect ile 1 öğe eklendi", total() == count + 1);
                Track home = form.Session.Document.Tracks.FirstOrDefault(t => t.Items.Any(i => i.Effect == "vignette"));
                EffectItem added = home == null ? null : home.Items.First(i => i.Effect == "vignette");
                Check("eklenen 'vignette', startMs = 2500 (bulunan " + (added != null ? added.StartMs.ToString() : "yok") + ")", added != null && added.StartMs == 2500);
                Check("2500'de başlayan efekt 3000'dekine biniyor: hemen üstteki yeni katmana girdi, eski üç efekt yerinde", added != null && form.Session.Document.Tracks.IndexOf(home) == form.Session.Document.Tracks.IndexOf(form.Session.Document.EffectsTrack) + 1
                    && string.Join(",", form.Session.Document.EffectsTrack.Items.Select(i => i.Id)) == "fx_1,fx_2,fx_3");

                Drop(form.Timeline, new TimelineDropData { Kind = TimelineDropKind.Pack, PackId = 1, Title = "Paket" }, x, y);
                Check("Paket bırakma (kütüphanesiz mod): belge değişmedi, durumda 'Kütüphane'", total() == count + 1 && form.StatusText.Contains("Kütüphane"));
            }
        }

        private static void Drop(TimelineView t, TimelineDropData data, int clientX, int clientY)
        {
            var obj = new DataObject();
            obj.SetData(typeof(TimelineDropData), data);
            Point screen = t.PointToScreen(new Point(clientX, clientY));
            var args = new DragEventArgs(obj, 0, screen.X, screen.Y, DragDropEffects.Copy, DragDropEffects.Copy);
            BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(TimelineView).GetMethod("OnDragEnter", f).Invoke(t, new object[] { args });
            typeof(TimelineView).GetMethod("OnDragOver", f).Invoke(t, new object[] { args });
            typeof(TimelineView).GetMethod("OnDragDrop", f).Invoke(t, new object[] { args });
            Application.DoEvents();
        }

        // ---------------------------------------------------------------- 11) hata yolu

        private static void Test11Error()
        {
            Section("11) Hatalı komut → belge değişmez, StatusChanged hata metni");
            using (var w = new World())
            {
                w.AddThree();
                w.Playhead = -500; // "Oynatma kafasına taşı" negatif startMs üretir
                long rev = w.Session.Revision;
                long start = w.Item("fx_1").StartMs;
                bool ok = w.Timeline.MoveItemToPlayhead("fx_1");
                Check("komut reddedildi", !ok);
                Check("belge değişmedi (revision ve startMs aynı)", w.Session.Revision == rev && w.Item("fx_1").StartMs == start);
                Check("StatusChanged hata verdi: \"" + (w.Errors.Count > 0 ? w.Errors[0] : "") + "\"", w.Errors.Count == 1 && w.Errors[0].Length > 0);
                Check("sürüklemede başlangıç 0'a kenetlenir (negatife gitmez)", DragLeftClamped(w));
            }
        }

        private static bool DragLeftClamped(World w)
        {
            w.Playhead = 9000;
            w.Timeline.Mods = Keys.Alt;
            w.Timeline.DragBar("fx_1", -500, 0);
            return w.Item("fx_1").StartMs == 0;
        }

        // ---------------------------------------------------------------- 12) görüntüler

        private static void Test12Images()
        {
            Section("12) Çizim PNG'leri");
            using (var w = new World(1100, 300))
            {
                w.AddThree();
                Must(w.Session.Execute("addEffect", Fx("vignette", 5000, 200, 1200, 800, "linear")));
                Must(w.Session.Execute("addEffect", Fx("rgbsplit", 6500, 50, 100, 1500, "bounce")));
                w.Session.Execute("addMarker", new JObject { ["atMs"] = 2000, ["label"] = "vuruş" });
                w.SetRealMedia(StripVideo()); // G34: PNG'lerde küçük resim şeridi ve dalga formu da görünsün
                w.Timeline.PixelsPerSecond = 100;
                w.Playhead = 4200;
                w.Timeline.SelectById("fx_2");
                Application.DoEvents();
                string path = Path.Combine(_dir, "timeline.png");
                double sigma = Capture(w.Timeline, path);
                Check("timeline.png yazıldı, boş değil (σ = " + sigma.ToString("0.0", CultureInfo.InvariantCulture) + ") → " + path, File.Exists(path) && sigma > 5);

                // Açık tema: G21'in açık zaman çizgisi renkleri (Timeline* belirteçleri) kullanılır
                MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
                Application.DoEvents();
                string lightPath = Path.Combine(_dir, "timeline_light.png");
                double lightSigma = Capture(w.Timeline, lightPath);
                Check("timeline_light.png yazıldı, boş değil (σ = " + lightSigma.ToString("0.0", CultureInfo.InvariantCulture) + ") → " + lightPath, File.Exists(lightPath) && lightSigma > 5);
                using (var bmp = new Bitmap(lightPath))
                {
                    Rectangle fx = w.Timeline.GetItemBounds("fx_1");   // efekt izinin boş yeri (G96: iz alçaldı, sabit y başka satıra denk geliyordu)
                    Color bg = bmp.GetPixel(bmp.Width - 20, fx.Y + fx.Height / 2);
                    Check("açık temada zaman çizgisi zemini açık renk (R+G+B = " + (bg.R + bg.G + bg.B) + " > 600)", bg.R + bg.G + bg.B > 600);
                }
                MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
                Application.DoEvents();
            }
            using (var form = NewEditorForm())
            {
                form.ClientSize = new Size(1280, 800);
                form.Timeline.SelectById("fx_3");
                Application.DoEvents();
                string path = Path.Combine(_dir, "editor_timeline.png");
                double sigma = Capture(form, path);
                Check("editor_timeline.png yazıldı, boş değil (σ = " + sigma.ToString("0.0", CultureInfo.InvariantCulture) + ") → " + path, File.Exists(path) && sigma > 5);
            }
        }

        private static double Capture(Control c, string path)
        {
            using (var bmp = new Bitmap(c.Width, c.Height))
            {
                c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
                bmp.Save(path, ImageFormat.Png);
                double sum = 0, sum2 = 0;
                long n = 0;
                for (int y = 0; y < bmp.Height; y += 2)
                    for (int x = 0; x < bmp.Width; x += 2)
                    {
                        Color p = bmp.GetPixel(x, y);
                        double l = 0.299 * p.R + 0.587 * p.G + 0.114 * p.B;
                        sum += l; sum2 += l * l; n++;
                    }
                double mean = sum / n;
                return Math.Sqrt(Math.Max(0, sum2 / n - mean * mean));
            }
        }

        // ---------------------------------------------------------------- 15) oynatma kafası = istenen konum

        /// <summary>Kontrolü çizip kafa renginde (TimelinePlayhead) olan piksellerin ortalama x'ini verir; yoksa -1.</summary>
        private static double PlayheadPixelX(TestTimeline t, int y)
        {
            Color want = MyProject.UI.UiTheme.TimelinePlayhead;   // G98: kafa kırmızı değil, yazı renginde (kırmızı darbe efektleriyle karışıyordu)
            using (var bmp = new Bitmap(t.Width, t.Height))
            {
                t.DrawToBitmap(bmp, new Rectangle(0, 0, t.Width, t.Height));
                double sum = 0;
                int n = 0;
                for (int x = 0; x < bmp.Width; x++)
                {
                    Color c = bmp.GetPixel(x, y);
                    if (Math.Abs(c.R - want.R) < 40 && Math.Abs(c.G - want.G) < 40 && Math.Abs(c.B - want.B) < 40) { sum += x; n++; }
                }
                return n == 0 ? -1 : sum / n;
            }
        }

        private static void Test15Playhead()
        {
            Section("15) Oynatma kafası: sürüklerken fareyle aynı x'te (istenen konum anında)");
            using (var w = new World())
            {
                // Sahte oynatıcı: Seek anında "istenen kare"yi günceller (PreviewPlayer.TargetFrame gibi); çizilen kare gecikse de kafa gecikmez
                w.Timeline.Attach(w.Session, Effects, () => w.Playhead, ms => { w.LastSeek = ms; w.Playhead = ms; });
                Application.DoEvents();
                int y = w.Timeline.HeaderHeight + 4;

                w.Timeline.Down(300, 5);
                bool allSame = true;
                double worstPx = 0;
                foreach (int mx in new[] { 400, 650, w.Timeline.ContentLeft + 20, 800, 500 })
                {
                    w.Timeline.Move(mx, 5);
                    // zamanlayıcıyı BEKLEMEDEN: Seek geri çağrısından hemen sonra kafa fare x'inde olmalı
                    int xHead = w.Timeline.XAtMs(w.Playhead);
                    if (Math.Abs(xHead - mx) > 1) allSame = false;
                    double drawn = PlayheadPixelX(w.Timeline, y);
                    worstPx = Math.Max(worstPx, Math.Abs(drawn - mx));
                    if (drawn < 0) worstPx = double.MaxValue;
                }
                w.Timeline.Up(500, 5);
                Check("kafa ms'i fare x'ine eşit (±1 px) her hareketten hemen sonra", allSame);
                Check("çizilen kafa çizgisi fare x'inde (en kötü sapma " + worstPx.ToString("0.0", CultureInfo.InvariantCulture) + " px ≤ 1.5)", worstPx <= 1.5);

                // Kafa oynatıcıdan (zamanlayıcı yolu) hareket edince de şerit güncellenir: tam yeniden çizimden aynı konumu verir
                w.Playhead = 6000;
                Application.DoEvents();
                System.Threading.Thread.Sleep(200);
                Application.DoEvents();
                double d2 = PlayheadPixelX(w.Timeline, y);
                int want = w.Timeline.XAtMs(6000);
                Check("dışarıdan (oynatma) hareket eden kafa doğru x'te çiziliyor (" + d2.ToString("0.0", CultureInfo.InvariantCulture) + " ≈ " + want + ")", Math.Abs(d2 - want) <= 1.5);
            }
        }

        // ---------------------------------------------------------------- 16) küçük resim şeridi + dalga formu (G34)

        private const int StripVideoMs = 10000;
        private static string _stripVideo;

        /// <summary>
        /// 10 sn test videosu (bir kez üretilir): rengi zamanla dönen testsrc2 (her döşeme farklı renk) +
        /// yarım saniyede bir vuran, sönümlenen 220 Hz ses (dalga formunda tepe/vadi görünsün).
        /// </summary>
        private static string StripVideo()
        {
            if (_stripVideo != null) return _stripVideo;
            string path = Path.Combine(_dir, "strips.mp4");
            RunFfmpeg("-nostdin -v error -y -f lavfi -i \"testsrc2=size=640x360:rate=30,hue=h=t*72\" "
                + "-f lavfi -i \"aevalsrc=0.7*sin(2*PI*220*t)*exp(-6*mod(t\\,0.5)):s=48000\" -t " + (StripVideoMs / 1000)
                + " -c:v libx264 -g 15 -pix_fmt yuv420p -c:a aac \"" + path + "\"");
            _stripVideo = path;
            return path;
        }

        private static void RunFfmpeg(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, StandardErrorEncoding = new UTF8Encoding(false)
            };
            using (var p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd(); // tek boru: senkron okumak kilitlenmez
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg başarısız (" + p.ExitCode + "): " + err.Trim());
            }
        }

        /// <summary>Video izinin orta satırını 24 px'lik parçalara böler; birbirinden belirgin farklı (ΣΔRGB &gt; 40) ortalama renk sayısı.</summary>
        private static int DistinctTileColors(Bitmap bmp, Rectangle track, int x0, int x1)
        {
            var colors = new List<int[]>();
            int y = track.Top + track.Height / 2;
            for (int x = Math.Max(0, x0) + 4; x + 24 < Math.Min(x1, bmp.Width); x += 24)
            {
                int r = 0, g = 0, b = 0;
                for (int i = 0; i < 24; i++) { Color c = bmp.GetPixel(x + i, y); r += c.R; g += c.G; b += c.B; }
                var avg = new[] { r / 24, g / 24, b / 24 };
                if (!colors.Any(c => Math.Abs(c[0] - avg[0]) + Math.Abs(c[1] - avg[1]) + Math.Abs(c[2] - avg[2]) <= 40)) colors.Add(avg);
            }
            return colors.Count;
        }

        /// <summary>Ses izinde dalga rengine yakın piksel içeren sütun sayısı (orta çizginin 2 px üstü).</summary>
        private static int WaveColumns(Bitmap bmp, Rectangle track, int x0, int x1, Color wave)
        {
            int y = track.Top + track.Height / 2 - 2, n = 0;
            for (int x = Math.Max(0, x0); x < Math.Min(x1, bmp.Width); x++)
            {
                Color c = bmp.GetPixel(x, y);
                if (Math.Abs(c.R - wave.R) + Math.Abs(c.G - wave.G) + Math.Abs(c.B - wave.B) < 30) n++;
            }
            return n;
        }

        private static Color ThemeColor(string name)
        {
            Type t = typeof(TimelineView).Assembly.GetType("MyProject.UI.UiTheme", true);
            const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            return (Color)t.GetProperty(name, f).GetValue(null, null);
        }

        private static Color WaveColor()
        {
            Type t = typeof(TimelineView).Assembly.GetType("MyProject.UI.UiTheme", true);
            MethodInfo blend = t.GetMethod("Blend", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return (Color)blend.Invoke(null, new object[] { ThemeColor("Accent"), ThemeColor("TimelineRuler"), 0.2 });
        }

        private static Bitmap Snapshot(Control c)
        {
            var bmp = new Bitmap(c.Width, c.Height);
            c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
            return bmp;
        }

        private static void Test16Strips()
        {
            Section("16) Küçük resim şeridi + ses dalga formu (G34)");
            string video = StripVideo();
            using (var w = new World(1000, 320))
            {
                w.AddThree();
                w.Timeline.PixelsPerSecond = 100;
                w.Timeline.ScrollMs = 0;

                // Yükleme arka planda: setMedia hemen döner, iz "hazırlanıyor" durumunda
                var sw = Stopwatch.StartNew();
                Must(w.Session.Execute("setMedia", new JObject
                {
                    ["path"] = video, ["fps"] = "30/1", ["durationMs"] = StripVideoMs, ["width"] = 640, ["height"] = 360
                }));
                long callMs = sw.ElapsedMilliseconds;
                bool loadingNow = w.Timeline.StripsLoading;
                Check("medya değişince UI donmaz: setMedia " + callMs + " ms'de döndü (≤ 200), yükleme arka planda (StripsLoading)", callMs <= 200 && loadingNow);
                w.Timeline.Refresh(); // yüklenirken çizim hatasız
                bool loaded = false;
                w.Timeline.StripsLoaded += (s, e) => loaded = true;
                while (!loaded && sw.ElapsedMilliseconds < 30000) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                Console.WriteLine("    yükleme " + sw.ElapsedMilliseconds + " ms, küçük resim " + w.Timeline.ThumbnailCount + ", kova " + w.Timeline.WaveformBucketCount
                    + (w.Timeline.StripsError != null ? ", hata: " + w.Timeline.StripsError : ""));
                Check("şerit yüklendi: 20 ±1 küçük resim (10 sn / 500 ms)", loaded && Math.Abs(w.Timeline.ThumbnailCount - 20) <= 1);
                Check("dalga formu yüklendi: 1000 ±2 kova", Math.Abs(w.Timeline.WaveformBucketCount - 1000) <= 2);

                int x0 = w.Timeline.XAtMs(0), x1 = w.Timeline.XAtMs(StripVideoMs);
                Rectangle vt = w.Timeline.VideoTrackBounds, at = w.Timeline.AudioTrackBounds;
                Check("izler efekt satırlarının altında, üst üste binmiyor (video " + vt + ", ses " + at + ")",
                    vt.Top >= w.Timeline.GetItemBounds("fx_3").Bottom && at.Top == vt.Bottom && at.Bottom <= w.Timeline.ClientSize.Height);
                int distinct, waveCols;
                using (Bitmap bmp = Snapshot(w.Timeline))
                {
                    distinct = DistinctTileColors(bmp, vt, x0, x1);
                    waveCols = WaveColumns(bmp, at, x0, x1, WaveColor());
                }
                Check("video izinde ≥ 5 farklı renkli döşeme (bulunan " + distinct + ")", distinct >= 5);
                Check("ses izinde dalga çizgileri: sütunların ≥ %30'u (bulunan " + waveCols + " / " + (x1 - x0) + ")", waveCols >= (x1 - x0) * 0.3);

                // Yakınlaştırma: kontrol yeniden çizer, izler yeni ölçekte yine dolu
                byte[] before = PixelsOf(w.Timeline, vt);
                w.Timeline.Mods = Keys.Control;
                w.Timeline.Wheel(200, 50, 120);
                w.Timeline.Wheel(200, 50, 120);
                w.Timeline.Wheel(200, 50, 120);
                w.Timeline.Mods = Keys.None;
                Application.DoEvents();
                byte[] after = PixelsOf(w.Timeline, vt);
                int zx0 = w.Timeline.XAtMs(0), zx1 = w.Timeline.XAtMs(StripVideoMs);
                int zDistinct, zWave;
                using (Bitmap bmp = Snapshot(w.Timeline))
                {
                    zDistinct = DistinctTileColors(bmp, vt, zx0, zx1);
                    zWave = WaveColumns(bmp, at, zx0, zx1, WaveColor());
                }
                int visible = Math.Min(zx1, w.Timeline.ClientSize.Width) - Math.Max(zx0, 0);
                Check("yakınlaştırma (" + w.Timeline.PixelsPerSecond.ToString("0.#", CultureInfo.InvariantCulture) + " px/sn) sonrası video izi yeniden çizildi (pikseller değişti)",
                    !before.SequenceEqual(after));
                Check("yakınlaşınca da ≥ 3 farklı döşeme rengi (" + zDistinct + ") ve dalga çizgileri (" + zWave + " / " + visible + ")", zDistinct >= 3 && zWave >= visible * 0.3);

                // Uzaklaştırma: 10 px/sn'de 10 sn = 100 px, kareler atlanır ama iz dolu
                w.Timeline.PixelsPerSecond = 10;
                w.Timeline.ScrollMs = 0;
                Application.DoEvents();
                using (Bitmap bmp = Snapshot(w.Timeline))
                    Check("uzaklaşınca (10 px/sn) video izi dolu: ≥ 2 farklı renk", DistinctTileColors(bmp, vt, w.Timeline.XAtMs(0), w.Timeline.XAtMs(StripVideoMs)) >= 2);

                // Eski davranış aynı: sürükleme, isabet testi (izler efekt satırı sayılmaz)
                w.Timeline.PixelsPerSecond = 100;
                w.Timeline.ScrollMs = 0;
                w.Timeline.Mods = Keys.Alt;
                long start = w.Item("fx_1").StartMs;
                w.Timeline.DragBar("fx_1", 50, 0);
                Check("şerit yüklüyken sürükleme aynı: +500 ±10 ms", Math.Abs(w.Item("fx_1").StartMs - start - 500) <= 10);
                w.Timeline.SelectById(null);
                w.Timeline.Down(w.Timeline.XAtMs(1500), vt.Top + vt.Height / 2);
                w.Timeline.Up(w.Timeline.XAtMs(1500), vt.Top + vt.Height / 2);
                Check("video izine tıklama: seçim yok, kafa oraya (" + w.LastSeek + " ≈ 1500)", w.Timeline.SelectedItemId == null && Math.Abs(w.LastSeek - 1500) <= 10);
                w.Timeline.Down(w.Timeline.XAtMs(4000), at.Top + at.Height / 2);
                w.Timeline.Up(w.Timeline.XAtMs(4000), at.Top + at.Height / 2);
                Check("ses izine tıklama: seçim yok, kafa oraya (" + w.LastSeek + " ≈ 4000)", w.Timeline.SelectedItemId == null && Math.Abs(w.LastSeek - 4000) <= 10);

                // Çizim hızı (bilgi): Bitmap'ler önbellekte, OnPaint byte[] → Bitmap çevirmez
                w.Timeline.Refresh();
                var pw = Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) w.Timeline.Refresh();
                Console.WriteLine("  BİLGİ  şerit + dalga ile ortalama tam çizim " + (pw.Elapsed.TotalMilliseconds / 20).ToString("0.0", CultureInfo.InvariantCulture) + " ms");

                // Medya değişince eski şerit atılır; ses olmayan video → "ses yok"
                string silent = Path.Combine(_dir, "strips_silent.mp4");
                RunFfmpeg("-nostdin -v error -y -f lavfi -i testsrc2=size=320x180:rate=30 -t 2 -c:v libx264 -pix_fmt yuv420p \"" + silent + "\"");
                bool ok = w.SetRealMedia(silent, 2000);
                Check("sessiz videoya geçiş: yeni şerit (4 ±1 kare), dalga formu boş (ses yok), hata yok",
                    ok && Math.Abs(w.Timeline.ThumbnailCount - 4) <= 1 && w.Timeline.WaveformBucketCount == 0 && w.Timeline.StripsError == null);
                Must(w.Session.Execute("setMedia", new JObject
                {
                    ["path"] = @"C:\sahte\yok.mp4", ["fps"] = "30/1", ["durationMs"] = 3000, ["width"] = 640, ["height"] = 360
                }));
                Application.DoEvents();
                Check("var olmayan dosya: şerit temizlendi, yükleme yok", w.Timeline.ThumbnailCount == 0 && !w.Timeline.StripsLoading && w.Timeline.WaveformBucketCount == -1);
            }

            // Görüntüler: iki temada PNG + gerçek ekran görüntüsü
            using (var w = new World(1100, 320))
            {
                w.AddThree();
                w.Session.Execute("addMarker", new JObject { ["atMs"] = 2000, ["label"] = "vuruş" });
                w.SetRealMedia(video);
                w.Timeline.MediaDisplayName = "tatil.mp4";
                w.Timeline.PixelsPerSecond = 100;
                w.Playhead = 4200;
                Application.DoEvents();
                foreach (bool light in new[] { false, true })
                {
                    MyProject.UI.UiTheme.SetTheme(light ? MyProject.UI.ThemeKind.Light : MyProject.UI.ThemeKind.Dark);
                    Application.DoEvents();
                    string suffix = light ? "light" : "dark";
                    string png = Path.Combine(_dir, "timeline_strips_" + suffix + ".png");
                    double sigma = Capture(w.Timeline, png);
                    int waveCols;
                    using (var bmp = new Bitmap(png)) waveCols = WaveColumns(bmp, w.Timeline.AudioTrackBounds, w.Timeline.XAtMs(0), w.Timeline.XAtMs(StripVideoMs), WaveColor());
                    Check("timeline_strips_" + suffix + ".png (σ = " + sigma.ToString("0.0", CultureInfo.InvariantCulture) + ", dalga sütunu " + waveCols + ") → " + png,
                        sigma > 5 && waveCols > 100);
                    string screen = Path.Combine(_dir, "screen_timeline_" + suffix + ".png");
                    double opacity = w.Form.Opacity;
                    w.Form.Opacity = 1;
                    string how;
                    // Gerçek ekran görüntüsü bilgi amaçlıdır: masaüstü kilitliyse CopyFromScreen hata verir, KALDI sayılmaz
                    try { how = SandboxShared.ScreenCapture.Capture(w.Form, screen, Application.DoEvents); }
                    catch (System.ComponentModel.Win32Exception ex) { how = "alınamadı: " + ex.Message + " (masaüstü kilitli ya da görüntü yok)"; }
                    w.Form.Opacity = opacity;
                    Console.WriteLine("    screen_timeline_" + suffix + ".png (" + how + ") → " + screen);
                }
                MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
                Application.DoEvents();
            }
        }

        private static byte[] PixelsOf(Control c, Rectangle r)
        {
            using (Bitmap bmp = Snapshot(c))
            {
                var bytes = new List<byte>();
                for (int y = r.Top + 2; y < r.Bottom - 2; y += 3)
                    for (int x = 0; x < r.Width; x += 3)
                    {
                        Color p = bmp.GetPixel(x, y);
                        bytes.Add(p.R); bytes.Add(p.G); bytes.Add(p.B);
                    }
                return bytes.ToArray();
            }
        }

        // ---------------------------------------------------------------- 13) başarım

        private static void Test13Perf()
        {
            Section("13) Başarım (50 öğe, tam yeniden çizim)");
            using (var w = new World(1200, 400))
            {
                for (int i = 0; i < 50; i++) Must(w.Session.Execute("addEffect", Fx(i % 2 == 0 ? "shake" : "flash", i * 200, 100, 300, 600)));
                Application.DoEvents();
                w.Timeline.Refresh(); // ısınma
                var sw = Stopwatch.StartNew();
                const int runs = 20;
                for (int i = 0; i < runs; i++) w.Timeline.Refresh();
                double ms = sw.Elapsed.TotalMilliseconds / runs;
                bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
                string text = "50 öğe, ortalama çizim " + ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms (hedef < 16)";
                if (strict) Check(text, ms < 16);
                else Console.WriteLine("  " + (ms < 16 ? "BİLGİ" : "UYARI") + "  " + text + " — VFX_PERF_STRICT=1 değil, kapı değil");
            }
        }
    }
}
