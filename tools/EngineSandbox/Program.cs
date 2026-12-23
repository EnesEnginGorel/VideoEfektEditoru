using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    /// <summary>
    /// MyProject.Engine'in konsol testi. Argümansız çalışır, çıktıyı %TEMP%\EngineSandbox'a yazar.
    /// Her kontrol GEÇTİ/KALDI yazar; sonda "TÜM KONTROLLER GEÇTİ", çıkış kodu 0/1.
    /// </summary>
    internal static partial class Program
    {
        private static int _failed;
        private static int _passed;
        private static string _outDir;
        private static DateTime _now;

        private static int Main()
        {
            if (Environment.GetCommandLineArgs().Contains(GcChildArg)) return GcChild();   // G89: çocuk süreç, çıktı klasörüne dokunmaz
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            _outDir = Path.Combine(Path.GetTempPath(), "EngineSandbox");
            if (Directory.Exists(_outDir)) Directory.Delete(_outDir, true);
            Directory.CreateDirectory(_outDir);

            // G87: Türkçe çıktı dökümünü al ve çık (karşılaştırma tabanı; değişiklikten önce üretildi)
            string dump = Environment.GetEnvironmentVariable("G87_DUMP");
            if (!string.IsNullOrEmpty(dump)) { File.WriteAllText(dump, G87Dump(), new System.Text.UTF8Encoding(false)); return 0; }
            string dump95 = Environment.GetEnvironmentVariable("G95_DUMP");   // G95: "layer"sız placeOnBeats tabanı
            if (!string.IsNullOrEmpty(dump95)) { File.WriteAllText(dump95, G95LegacyDump(), new System.Text.UTF8Encoding(false)); return 0; }

            try
            {
                if (Environment.GetCommandLineArgs().Contains("--g89")) { T_G89(); T_G89Gc(); return Summary(); }   // yalnız G89 (geliştirirken)
                if (Environment.GetCommandLineArgs().Contains("--g94")) { T_G94(); return Summary(); }   // yalnız G94
                if (Environment.GetCommandLineArgs().Contains("--g95")) { T_G95(); return Summary(); }   // yalnız G95
                if (Environment.GetCommandLineArgs().Contains("--g99")) { T_G99(); return Summary(); }   // yalnız G99
                if (Environment.GetCommandLineArgs().Contains("--g106")) { T_G106(); return Summary(); }   // yalnız G106
                if (Environment.GetCommandLineArgs().Contains("--g109")) { T_G109(); return Summary(); }   // yalnız G109
                if (Environment.GetCommandLineArgs().Contains("--g101")) { T_G101(); return Summary(); }   // yalnız G101
                var all = new Action[]
                {
                    T01_TimeMap, T02_JsonRoundTrip, T03_CommandList, T04_AddEffectDefaults, T05_Errors, T06_PlacePack, T07_Batch, T08_UndoRedo,
                    T09_Coalescing, T10_HistoryLimit, T11_MoveItem, T12_Describe, T13_Ids, T14_Save, T15_Snapshot, T16_LlmScenario,
                    T17_Catalog, T18_ResultJson, T19_Performance, T20_SourcePathAndReplace, T21_MigrationV1, T22_Animatable, T23_SpeedIntegral, T24_ClipCommands,
                    T25_KeyframeAndMisc, T26_Determinism, T27_ActiveAt, T28_BreakOnPurpose, T29_G50Curves, T30_G50Commands, T31_G50bHold, T_G42_Mixer,
                    T_G42_Track, T_G57_Commands, T_G43_Commands, T_G43b_Commands, T_G43c_Commands, T_G44_Commands, T_G57B_Commands, T_G65,
                    T_G45, T_G64, T_G46, T_G60, T_G53, T_G67, T_G67b, T_G63,
                    T_G59, T_G63b, T_G68, T_G69, T_G70, T_G71, T_G72, T_G74,
                    T_G76, T_G77, T_G82, T_G83, T_G84, T_G80, T_G86, T_G81,
                    T_G87, T_T51, T_G89, T_G89Gc, T_G101, T_G94, T_G95, T_G99,
                    T_G106, T_G109
                };
                // --bolum=2/3: listenin ikinci üçte biri (parçalar ayrı TEMP ile aynı anda koşulabilir). Argümansız: hepsi, sırayla.
                string part = Environment.GetCommandLineArgs().FirstOrDefault(x => x.StartsWith("--bolum=", StringComparison.Ordinal));
                int[] of = part == null ? new[] { 1, 1 } : part.Substring(8).Split('/').Select(int.Parse).ToArray();
                if (part != null) Directory.CreateDirectory(_g45Dir = _g46Dir = Path.Combine(_outDir, "ortak"));   // tam koşuda bunu T_G45/T_G46 kurar, sonrakiler kullanır
                for (int i = all.Length * (of[0] - 1) / of[1]; i < all.Length * of[0] / of[1]; i++) all[i]();
            }
            catch (Exception ex)
            {
                Check("beklenmeyen istisna", false, ex.ToString());
            }

            return Summary();
        }

        private static int Summary()
        {
            Console.WriteLine();
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _passed + ")"); return 0; }
            Console.WriteLine(_failed + " KONTROL KALDI (" + _passed + " geçti)");
            return 1;
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static void Check(string name, bool ok, string detail = null)
        {
            if (ok) _passed++; else _failed++;
            Console.WriteLine((ok ? "GEÇTİ  " : "KALDI  ") + name + (!ok && detail != null ? "  -> " + detail : ""));
        }

        private static void Section(string title)
        {
            Console.WriteLine();
            Console.WriteLine("== " + title);
        }

        private static EditorSession NewSession(ProjectDocument doc = null)
        {
            _now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            if (doc == null) doc = ProjectDocument.CreateEmpty(new FrameRate(30, 1));
            return new EditorSession(doc, new BuiltInEffectSource(), () => _now, 42);
        }

        private static void Tick(int ms) { _now = _now.AddMilliseconds(ms); }

        private static CommandResult Run(EditorSession s, string command, string argsJson)
        {
            return s.Execute(command, JObject.Parse(argsJson));
        }

        /// <summary>Hata beklenen komut: kod, ipucunda aranan metin ve revision'ın değişmemesi denetlenir.</summary>
        private static void ExpectError(EditorSession s, string label, string command, string argsJson, string code, string hintContains, string pathContains = null)
        {
            long rev = s.Revision;
            string before = s.Document.ToJson();
            CommandResult r = Run(s, command, argsJson);
            EngineError e = r.Errors.FirstOrDefault();
            bool ok = !r.Ok && e != null && e.Code == code
                      && (hintContains == null || (e.Hint != null && e.Hint.Contains(hintContains)))
                      && (pathContains == null || (e.Path != null && e.Path.Contains(pathContains)))
                      && s.Revision == rev && s.Document.ToJson() == before;
            Check(label, ok, r.Ok ? "hata beklenirdi" : (e == null ? "hata yok" : e + " | revision " + rev + "→" + s.Revision));
        }

        private static string Json(string s) { return s; }

        // Test 12'nin beklenen metni (biçim bağlayıcı; birebir)
        private const string ExpectedDescribe =
            "Proje · v2 · 30/1 fps · tuval 1920x1080 #000000 · medya: klip.mp4 (12.400 sn, 1920x1080)\n" +
            "İzler (alttan üste, 2):\n" +
            "  1. trk_v2 video\n" +
            "     cl_1 md_1 0.000–12.400 sn  kaynak 0.000–12.400 hız=1\n" +
            "  2. trk_1 effects (2 efekt)\n" +
            "Efekt zinciri (2):\n" +
            "  1. fx_1 shake      3.200–3.540 sn  amplitude=20 frequency=14  int=1 mix=1 seed=48211\n" +
            "  2. fx_2 flash      3.200–3.483 sn  strength=0.85 color=#FFE0A0 shape=0(Tam ekran) cx=0.5 cy=0.5  int=0.6 mix=1 seed=7\n" +
            "  shake → gelişmiş: frequency · stil: Titrek, Deprem, Yumruk, Hafif el\n" +
            "  flash → seçim shape=[0=Tam ekran|1=Işınsal|2=Yatay şerit] · gelişmiş: cx, cy · tutamak: point(cx,cy) · stil: Beyaz flaş, Sıcak patlama, Şerit tarama, Yumuşak parıltı\n" +
            "İşaretler (1):\n" +
            "  mk_1 3.200 sn \"vuruş\"";

        private static EditorSession DescribeSession()
        {
            EditorSession s = NewSession();
            Run(s, "setMedia", "{\"path\":\"C:\\\\videolar\\\\klip.mp4\",\"fps\":\"30/1\",\"durationMs\":12400,\"width\":1920,\"height\":1080}");
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":3200,\"params\":{\"amplitude\":20},\"seed\":48211}");
            Run(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":3200,\"params\":{\"color\":\"#FFE0A0\"},\"intensity\":0.6,\"seed\":7}");
            Run(s, "addMarker", "{\"atMs\":3200,\"label\":\"vuruş\"}");
            return s;
        }

        // ---------------------------------------------------------------- Testler

        private static void T01_TimeMap()
        {
            Section("1) TimeMap");
            var f30 = new FrameRate(30, 1);
            Check("30/1: 1000 ms → 30", TimeMap.FrameAtMs(f30, 1000) == 30);
            Check("30/1: 33 ms → 1", TimeMap.FrameAtMs(f30, 33) == 1);
            Check("30/1: 16 ms → 0", TimeMap.FrameAtMs(f30, 16) == 0);
            Check("30/1: 17 ms → 1", TimeMap.FrameAtMs(f30, 17) == 1);
            var ntsc = new FrameRate(30000, 1001);
            Check("30000/1001: 1001000 ms → 30000 (tam)", TimeMap.FrameAtMs(ntsc, 1001000) == 30000);
            Check("30000/1001: MsOfFrame(30000) = 1001000", TimeMap.MsOfFrame(ntsc, 30000) == 1001000.0);
            Check("SecondsOfMs(1500) = 1.5", TimeMap.SecondsOfMs(1500) == 1.5);
        }

        private static void T02_JsonRoundTrip()
        {
            Section("2) Belge JSON gidiş-dönüş ve sürüm");
            ProjectDocument empty = ProjectDocument.CreateEmpty(new FrameRate(30, 1));
            string j1 = empty.ToJson();
            ProjectLoadResult r = ProjectDocument.Parse(j1);
            Check("boş belge Parse başarılı", r.Success, string.Join("; ", r.Errors.Select(e => e.ToString())));
            Check("ToJson → Parse → ToJson bayt bayt aynı", r.Success && r.Document.ToJson() == j1);
            Check("boş belgede schemaVersion 2 ve tek trk_1", j1.Contains("\"schemaVersion\": 2") && j1.Contains("\"trk_1\""));
            Console.WriteLine(j1);

            ProjectLoadResult noVer = ProjectDocument.Parse("{\"fps\":\"30/1\"}");
            Check("schemaVersion yok → SCHEMA_VERSION", !noVer.Success && noVer.Errors[0].Code == "SCHEMA_VERSION" && noVer.Errors[0].Message.Contains("eksik"));
            string v3 = j1.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 3");
            ProjectLoadResult newer = ProjectDocument.Parse(v3);
            Check("schemaVersion 3 → SCHEMA_VERSION (v3 / v2 mesajı)", !newer.Success && newer.Errors[0].Code == "SCHEMA_VERSION"
                  && newer.Errors[0].Message.Contains("v3") && newer.Errors[0].Message.Contains("v2"), newer.Errors.FirstOrDefault()?.Message);
            ProjectLoadResult broken = ProjectDocument.Parse("{ \"schemaVersion\": 1, ");
            Check("bozuk JSON → INVALID_JSON (konumlu)", !broken.Success && broken.Errors[0].Code == "INVALID_JSON" && broken.Errors[0].Message.Contains("satır"), broken.Errors.FirstOrDefault()?.Message);

            // Anlaşılır doğrulama hataları
            string badKind = j1.Replace("\"kind\": \"effects\"", "\"kind\": \"ses\"");
            ProjectLoadResult bk = ProjectDocument.Parse(badKind);
            Check("bilinmeyen iz türü → INVALID_VALUE", !bk.Success && bk.Errors.Any(e => e.Code == "INVALID_VALUE" && e.Path == "tracks[0].kind"));
            string dupe = ("{\"schemaVersion\":1,\"fps\":\"30/1\",\"media\":null,\"tracks\":[{\"id\":\"trk_1\",\"kind\":\"effects\",\"items\":["
                + Item("fx_1", 100) + "," + Item("fx_1", 200) + "]}],\"markers\":[],\"idCounters\":{\"fx\":1,\"mk\":0}}");
            ProjectLoadResult dp = ProjectDocument.Parse(dupe);
            Check("kimlik çakışması → hata", !dp.Success && dp.Errors.Any(e => e.Message.Contains("birden fazla")));
            string neg = dupe.Replace(Item("fx_1", 200), Item("fx_2", -5));
            ProjectLoadResult ng = ProjectDocument.Parse(neg);
            Check("negatif zaman → OUT_OF_RANGE", !ng.Success && ng.Errors.Any(e => e.Code == "OUT_OF_RANGE" && e.Path.EndsWith("startMs")), string.Join("; ", ng.Errors));
            Check("Migrations: Steps[1] (v1→v2) tanımlı", ProjectMigrations.Steps.Length == 2 && ProjectMigrations.Steps[1] != null);
        }

        private static string Item(string id, long start)
        {
            return "{\"id\":\"" + id + "\",\"effect\":\"shake\",\"label\":null,\"startMs\":" + start + ",\"seed\":5,\"intensity\":1,\"mix\":1,\"params\":{},"
                 + "\"envelope\":{\"attackMs\":40,\"holdMs\":0,\"decayMs\":300,\"curve\":\"exp\"},\"sourcePackId\":null}";
        }

        private static void T03_CommandList()
        {
            Section("3) Komut listesi");
            Console.WriteLine(CommandRegistry.ToJson());
            JArray arr = JArray.Parse(CommandRegistry.ToJson());
            Check("en az 29 komut (9 v1 + 19 şema 2 + G42 setTrack)", arr.Count >= 29 && CommandRegistry.All.Count == arr.Count, "sayı " + arr.Count);
            bool filled = arr.All(c => !string.IsNullOrWhiteSpace((string)c["description"]) && c["argsSchema"] is JObject && ((JObject)c["argsSchema"]).Count > 0);
            Check("her birinin description ve argsSchema'sı dolu", filled);
            JToken add = arr.First(c => (string)c["name"] == "addEffect");
            var req = ((JArray)add["argsSchema"]["required"]).Select(t => (string)t).ToArray();
            Check("addEffect required = [effect, startMs]", req.Length == 2 && req[0] == "effect" && req[1] == "startMs");
            Check("addEffect additionalProperties=false", (bool)add["argsSchema"]["additionalProperties"] == false);
            string[] expected = { "setMedia", "addEffect", "removeItem", "setParam", "setItem", "moveItem", "placePack", "addMarker", "removeMarker",
                "addMedia", "addClip", "moveClip", "trimClip", "splitAt", "setClip", "setTransform", "setCanvas", "setCamera", "setMask",
                "setKeyframe", "removeKeyframe", "clearKeyframes", "addText", "setText", "groupItems", "ungroup", "addTrack", "moveTrack", "setTrack" };
            Check("beklenen 29 ad", expected.All(n => arr.Any(c => (string)c["name"] == n)), string.Join(",", expected.Where(n => !arr.Any(c => (string)c["name"] == n))));
        }

        private static void T04_AddEffectDefaults()
        {
            Section("4) setMedia + addEffect varsayılanları");
            EditorSession s = NewSession();
            CommandResult m = Run(s, "setMedia", "{\"path\":\"klip.mp4\",\"fps\":\"30\",\"durationMs\":12400,\"width\":1920,\"height\":1080}");
            Check("setMedia Ok, fps normalleşti (30/1)", m.Ok && s.Document.Fps == "30/1" && s.Document.Media.DurationMs == 12400);
            CommandResult r = Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":3200,\"params\":{\"amplitude\":20}}");
            Check("addEffect Ok, CreatedIds [fx_1]", r.Ok && r.CreatedIds.Count == 1 && r.CreatedIds[0] == "fx_1", r.ToJson());
            EffectItem it = s.Document.FindItem("fx_1");
            Check("amplitude=20", it != null && (double)it.Params["amplitude"] == 20.0);
            Check("eksik frequency varsayılanla dolduruldu (14)", it != null && (double)it.Params["frequency"] == 14.0);
            Check("zarf efektten kopyalandı (40/0/300/exp)", it != null && it.Envelope.AttackMs == 40 && it.Envelope.HoldMs == 0 && it.Envelope.DecayMs == 300 && it.Envelope.Curve == "exp");
            Check("seed 1..16777215 arasında", it != null && it.Seed >= 1 && it.Seed <= 16777215, it == null ? "" : it.Seed.ToString());
            Check("revision 2 (setMedia + addEffect)", s.Revision == 2);
        }

        private static void T05_Errors()
        {
            Section("5) Hatalar (kod + ipucu)");
            EditorSession s = NewSession();
            Run(s, "setMedia", "{\"path\":\"klip.mp4\",\"fps\":\"30/1\",\"durationMs\":12400,\"width\":1920,\"height\":1080}");
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":100}");

            ExpectError(s, "UNKNOWN_EFFECT 'shak' → öneri 'shake'", "addEffect", "{\"effect\":\"shak\",\"startMs\":0}", "UNKNOWN_EFFECT", "shake");
            // Liste ilk 15 kodu verir (alfabetik); M2'de efekt sayısı arttıkça belli bir kod listede olmayabilir: etikete bak
            ExpectError(s, "UNKNOWN_EFFECT öneri yoksa geçerli kodlar listelenir", "addEffect", "{\"effect\":\"zzzzzzzz\",\"startMs\":0}", "UNKNOWN_EFFECT", "geçerli efektler: ");
            ExpectError(s, "UNKNOWN_PARAM 'amplitud' → 'amplitude'", "addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"params\":{\"amplitud\":20}}", "UNKNOWN_PARAM", "amplitude", "args.params.amplitud");
            ExpectError(s, "OUT_OF_RANGE amplitude 120 (ipucu 0..80)", "addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"params\":{\"amplitude\":120}}", "OUT_OF_RANGE", "0..80", "args.params.amplitude");
            ExpectError(s, "UNKNOWN_ARG 'strtMs' → 'startMs'", "addEffect", "{\"effect\":\"shake\",\"strtMs\":0,\"startMs\":0}", "UNKNOWN_ARG", "startMs", "args.strtMs");
            ExpectError(s, "MISSING_ARG startMs", "addEffect", "{\"effect\":\"shake\"}", "MISSING_ARG", "startMs", "args.startMs");
            ExpectError(s, "BAD_TYPE startMs 'abc'", "addEffect", "{\"effect\":\"shake\",\"startMs\":\"abc\"}", "BAD_TYPE", "tamsayı", "args.startMs");
            ExpectError(s, "INVALID_COLOR 'kırmızı'", "addEffect", "{\"effect\":\"flash\",\"startMs\":0,\"params\":{\"color\":\"kırmızı\"}}", "INVALID_COLOR", "#RRGGBB", "args.params.color");
            ExpectError(s, "NOT_FOUND removeItem fx_99", "removeItem", "{\"id\":\"fx_99\"}", "NOT_FOUND", "fx_1");
            ExpectError(s, "UNKNOWN_COMMAND 'addEfect' → 'addEffect'", "addEfect", "{}", "UNKNOWN_COMMAND", "addEffect", "command");
            ExpectError(s, "OUT_OF_RANGE startMs 99999 (medya 12400)", "addEffect", "{\"effect\":\"shake\",\"startMs\":99999}", "OUT_OF_RANGE", "12399", "args.startMs");
            ExpectError(s, "OUT_OF_RANGE intensity 5 (0..4)", "addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"intensity\":5}", "OUT_OF_RANGE", "0..4");
            ExpectError(s, "INVALID_VALUE curve 'zigzag'", "addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"curve\":\"zigzag\"}}", "INVALID_VALUE", "exp");
            ExpectError(s, "OUT_OF_RANGE zarf toplamı 0", "addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"attackMs\":0,\"holdMs\":0,\"decayMs\":0}}", "OUT_OF_RANGE", "1..60000");
            ExpectError(s, "setParam sayı yerine metin → BAD_TYPE", "setParam", "{\"id\":\"fx_1\",\"name\":\"amplitude\",\"value\":\"çok\"}", "BAD_TYPE", "0..80");
            ExpectError(s, "setItem alansız → MISSING_ARG", "setItem", "{\"id\":\"fx_1\"}", "MISSING_ARG", "startMs");
            ExpectError(s, "moveItem aralık dışı → OUT_OF_RANGE", "moveItem", "{\"id\":\"fx_1\",\"toIndex\":5}", "OUT_OF_RANGE", "0..0");

            long rev = s.Revision;
            CommandResult je = s.Execute("{\"command\":");
            Check("Execute(bozuk JSON) → INVALID_JSON, revision aynı", !je.Ok && je.Errors[0].Code == "INVALID_JSON" && s.Revision == rev);
            Console.WriteLine("Örnek hata sonucu:");
            Console.WriteLine(Run(s, "addEffect", "{\"effect\":\"shak\",\"strtMs\":3200}").ToJson());
        }

        private static void T06_PlacePack()
        {
            Section("6) placePack");
            EditorSession s = NewSession();
            CommandResult r = Run(s, "placePack", "{\"atMs\":3200,\"sourcePackId\":9,\"items\":["
                + "{\"effect\":\"shake\",\"offsetMs\":0},"
                + "{\"effect\":\"flash\",\"offsetMs\":0,\"params\":{\"color\":\"#FFE0A0\"},\"intensity\":0.6,\"seed\":7},"
                + "{\"effect\":\"shake\",\"offsetMs\":250}]}");
            Check("3 kimlik sırayla", r.Ok && string.Join(",", r.CreatedIds) == "fx_1,fx_2,fx_3", r.ToJson());
            var items = s.Document.EffectsTrack.Items;
            Check("startMs 3200/3200/3450", items.Count == 3 && items[0].StartMs == 3200 && items[1].StartMs == 3200 && items[2].StartMs == 3450);
            Check("flash: renk, şiddet, seed", items[1].Effect == "flash" && (string)items[1].Params["color"] == "#FFE0A0" && items[1].Intensity == 0.6 && items[1].Seed == 7);
            Check("sourcePackId her öğede 9", items.All(i => i.SourcePackId == 9));
            // Hepsi ya da hiçbiri
            long rev = s.Revision;
            string before = s.Document.ToJson();
            CommandResult bad = Run(s, "placePack", "{\"atMs\":0,\"items\":[{\"effect\":\"shake\",\"offsetMs\":0},{\"effect\":\"nope\",\"offsetMs\":10}]}");
            Check("paket içinde hata → hiçbiri eklenmedi", !bad.Ok && bad.Errors[0].Path == "args.items[1].effect" && s.Document.ToJson() == before && s.Revision == rev, bad.Errors.FirstOrDefault()?.ToString());
        }

        private static void T07_Batch()
        {
            Section("7) Batch atomikliği");
            EditorSession s = NewSession();
            string before = s.Document.ToJson();
            long rev = s.Revision;
            CommandResult r = s.Execute("[{\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":100}},"
                + "{\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":-1}}]");
            Check("hatalı batch: hiçbiri eklenmedi, revision aynı", !r.Ok && s.Document.ToJson() == before && s.Revision == rev && !s.CanUndo);
            Check("kendi kodu (BATCH_FAILED değil) ve Path batch[1]...", r.Errors[0].Code != "BATCH_FAILED" && r.Errors[0].Path.StartsWith("batch[1].args"), r.Errors[0].ToString());
            CommandResult r2 = s.Execute("[{\"command\":\"nope\",\"args\":{}}]");
            Check("batch içinde UNKNOWN_COMMAND, Path batch[0].command", r2.Errors[0].Code == "UNKNOWN_COMMAND" && r2.Errors[0].Path == "batch[0].command");

            string empty = s.Document.ToJson();
            CommandResult ok = s.Execute("[{\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":100}},"
                + "{\"command\":\"addMarker\",\"args\":{\"atMs\":50}},"
                + "{\"command\":\"setParam\",\"args\":{\"id\":\"fx_1\",\"name\":\"amplitude\",\"value\":30}}]");
            Check("geçerli 3 komutluk batch Ok (sonraki komut öncekinin kimliğini kullanabilir)", ok.Ok && s.Document.FindItem("fx_1") != null && (double)s.Document.FindItem("fx_1").Params["amplitude"] == 30.0, ok.ToJson());
            Check("batch revision +1", s.Revision == rev + 1);
            s.Undo();
            Check("tek Undo hepsini geri aldı", s.Document.ToJson() == empty && !s.CanUndo);
        }

        private static void T08_UndoRedo()
        {
            Section("8) Undo/Redo");
            EditorSession s = NewSession();
            string empty = s.Document.ToJson();
            Run(s, "setMedia", "{\"path\":\"a.mp4\",\"fps\":\"30/1\",\"durationMs\":10000,\"width\":1280,\"height\":720}"); Tick(2000);
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":100,\"seed\":3}"); Tick(2000);
            Run(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":200,\"seed\":4}"); Tick(2000);
            Run(s, "addMarker", "{\"atMs\":500}"); Tick(2000);
            Run(s, "setParam", "{\"id\":\"fx_1\",\"name\":\"amplitude\",\"value\":33}");
            string finalJson = s.Document.ToJson();
            int undos = 0;
            while (s.CanUndo) { s.Undo(); undos++; }
            Check("5 Undo", undos == 5, "undo sayısı " + undos);
            Check("5 Undo sonrası belge boş belgeyle aynı", s.Document.ToJson() == empty);
            Check("Undo çağrısı geçmiş bitince false", !s.Undo());
            int redos = 0;
            while (s.CanRedo) { s.Redo(); redos++; }
            Check("5 Redo → son hâl aynı JSON", redos == 5 && s.Document.ToJson() == finalJson);
            s.Undo(); s.Undo();
            Check("Undo sonrası CanRedo", s.CanRedo);
            Run(s, "addMarker", "{\"atMs\":900}");
            Check("yeni komut redo geçmişini sildi", !s.CanRedo && !s.Redo());
            var events = new List<string>();
            s.Changed += (o, e) => events.Add(e.Reason + "@" + e.Revision);
            long rev = s.Revision;
            s.Undo(); s.Redo();
            Check("Changed olayı (undo, redo) ve revision artışı", events.Count == 2 && events[0].StartsWith("undo") && events[1].StartsWith("redo") && s.Revision == rev + 2);
        }

        private static void T09_Coalescing()
        {
            Section("9) Birleştirme");
            EditorSession s = NewSession();
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":100,\"params\":{\"amplitude\":20}}");
            Tick(2000);
            for (int v = 21; v <= 40; v++) { Tick(100); Run(s, "setParam", "{\"id\":\"fx_1\",\"name\":\"amplitude\",\"value\":" + v + "}"); }
            Check("20 setParam sonrası amplitude 40", (double)s.Document.FindItem("fx_1").Params["amplitude"] == 40.0);
            s.Undo();
            Check("TEK Undo amplitude'u eski değere (20) döndürdü", (double)s.Document.FindItem("fx_1").Params["amplitude"] == 20.0);
            Check("addEffect adımı hâlâ duruyor", s.CanUndo && s.Document.FindItem("fx_1") != null);
            s.Redo();

            Tick(2000);
            Run(s, "setParam", "{\"id\":\"fx_1\",\"name\":\"amplitude\",\"value\":50}");
            Tick(1500);
            Run(s, "setParam", "{\"id\":\"fx_1\",\"name\":\"amplitude\",\"value\":51}");
            s.Undo();
            Check("1500 ms ara → iki ayrı adım (Undo 50'ye döndü)", (double)s.Document.FindItem("fx_1").Params["amplitude"] == 50.0);
            s.Redo();

            Tick(100);
            Run(s, "setParam", "{\"id\":\"fx_1\",\"name\":\"frequency\",\"value\":20}");
            Tick(100);
            Run(s, "setParam", "{\"id\":\"fx_1\",\"name\":\"amplitude\",\"value\":52}");
            s.Undo();
            Check("farklı param adı → ayrı adım (amplitude 51'e döndü, frequency 20 kaldı)",
                (double)s.Document.FindItem("fx_1").Params["amplitude"] == 51.0 && (double)s.Document.FindItem("fx_1").Params["frequency"] == 20.0);

            // setItem aynı id: birleşir; batch/undo birleştirmeyi keser
            EditorSession s2 = NewSession();
            Run(s2, "addEffect", "{\"effect\":\"shake\",\"startMs\":100}");
            Tick(2000);
            Run(s2, "setItem", "{\"id\":\"fx_1\",\"startMs\":200}"); Tick(100);
            Run(s2, "setItem", "{\"id\":\"fx_1\",\"startMs\":300}"); Tick(100);
            s2.Execute("[{\"command\":\"setItem\",\"args\":{\"id\":\"fx_1\",\"startMs\":400}}]"); Tick(100);
            Run(s2, "setItem", "{\"id\":\"fx_1\",\"startMs\":500}");
            s2.Undo(); // 500 ayrı adım (batch kesti)
            Check("batch birleştirmeyi kesti", s2.Document.FindItem("fx_1").StartMs == 400);
            s2.Undo();
            Check("batch tek adım; öncesindeki iki setItem birleşik", s2.Document.FindItem("fx_1").StartMs == 300);
            s2.Undo();
            Check("birleşik setItem'ler tek Undo ile 100'e döndü", s2.Document.FindItem("fx_1").StartMs == 100);
        }

        private static void T10_HistoryLimit()
        {
            Section("10) Geçmiş sınırı");
            EditorSession s = NewSession();
            for (int i = 0; i < 250; i++) Run(s, "addMarker", "{\"atMs\":" + i + "}");
            int count = 0;
            while (s.CanUndo) { s.Undo(); count++; }
            Check("250 komut → 200 kez Undo mümkün, 201. değil", count == 200, "sayı " + count);
            Check("en eski 50 adım düştü: 50 işaret kaldı", s.Document.Markers.Count == 50, "işaret " + s.Document.Markers.Count);
        }

        private static void T11_MoveItem()
        {
            Section("11) moveItem");
            EditorSession s = NewSession();
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":100,\"seed\":1}");
            Run(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":200,\"seed\":2}");
            Run(s, "addEffect", "{\"effect\":\"rgbsplit\",\"startMs\":300,\"seed\":3,\"index\":0}");
            string ids1 = string.Join(",", s.Document.EffectsTrack.Items.Select(i => i.Id));
            Check("addEffect index:0 başa ekledi (fx_3,fx_1,fx_2)", ids1 == "fx_3,fx_1,fx_2", ids1);
            string d1 = s.DescribeProject();
            CommandResult r = Run(s, "moveItem", "{\"id\":\"fx_3\",\"toIndex\":2}");
            string ids2 = string.Join(",", s.Document.EffectsTrack.Items.Select(i => i.Id));
            Check("moveItem sonrası sıra fx_1,fx_2,fx_3", r.Ok && ids2 == "fx_1,fx_2,fx_3", ids2);
            string d2 = s.DescribeProject();
            Check("DescribeProject sırası da değişti", d1 != d2 && d2.IndexOf("fx_1") < d2.IndexOf("fx_2") && d2.IndexOf("fx_2") < d2.IndexOf("fx_3") && d1.IndexOf("fx_3") < d1.IndexOf("fx_1"));
        }

        private static void T12_Describe()
        {
            Section("12) DescribeProject");
            EditorSession s = DescribeSession();
            string text = s.DescribeProject();
            Console.WriteLine(text);
            Check("çıktı beklenen metinle BİREBİR aynı", text == ExpectedDescribe);
            EditorSession empty = NewSession();
            Check("boş proje: medya yok / Efekt zinciri (0): —",
                empty.DescribeProject() == "Proje · v2 · 30/1 fps · tuval 1920x1080 #000000 · medya: yok\nİzler (alttan üste, 1):\n  1. trk_1 effects (0 efekt)\nEfekt zinciri (0): —\nİşaretler (0): —", empty.DescribeProject());
        }

        private static void T13_Ids()
        {
            Section("13) Kimlikler asla yeniden kullanılmaz");
            EditorSession s = NewSession();
            for (int i = 0; i < 3; i++) Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":" + (i * 100) + "}");
            Run(s, "removeItem", "{\"id\":\"fx_3\"}");
            CommandResult r = Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":500}");
            Check("fx_3 silindi; yeni efekt fx_4 (fx_3 verilmedi)", r.Ok && r.CreatedIds[0] == "fx_4", string.Join(",", r.CreatedIds));
            string path = Path.Combine(_outDir, "ids.vfxproj");
            ProjectFile.Save(path, s.Document);
            ProjectLoadResult loaded = ProjectFile.Load(path);
            EditorSession s2 = NewSession(loaded.Document);
            CommandResult r2 = Run(s2, "addEffect", "{\"effect\":\"shake\",\"startMs\":600}");
            Check("kaydet-aç sonrası yeni efekt fx_5", loaded.Success && r2.CreatedIds.Count == 1 && r2.CreatedIds[0] == "fx_5", string.Join(",", r2.CreatedIds));

            // Undo sayacı da geri alır: silme sonrası sayaç belgenin parçası
            s2.Undo();
            CommandResult r3 = Run(s2, "addEffect", "{\"effect\":\"shake\",\"startMs\":700}");
            Check("Undo sayacı da geri aldı (yeniden fx_5)", r3.CreatedIds.Count == 1 && r3.CreatedIds[0] == "fx_5");

            string hand = "{\"schemaVersion\":1,\"fps\":\"30/1\",\"media\":null,\"tracks\":[{\"id\":\"trk_1\",\"kind\":\"effects\",\"items\":["
                + Item("fx_1", 100) + "," + Item("fx_7", 200) + "]}],\"markers\":[],\"idCounters\":{\"fx\":1,\"mk\":0}}";
            ProjectLoadResult hp = ProjectDocument.Parse(hand);
            Check("elle düzenlenmiş JSON: sayaç 7'ye yükseltildi", hp.Success && hp.Document.IdCounters["fx"] == 7, string.Join("; ", hp.Errors));
            EditorSession s3 = NewSession(hp.Document);
            CommandResult r4 = Run(s3, "addEffect", "{\"effect\":\"shake\",\"startMs\":0}");
            Check("yeni efekt fx_8", r4.Ok && r4.CreatedIds[0] == "fx_8", string.Join(",", r4.CreatedIds));
        }

        private static void T14_Save()
        {
            Section("14) Atomik kayıt");
            EditorSession s = DescribeSession();
            string path = Path.Combine(_outDir, "proje.vfxproj");
            ProjectFile.Save(path, s.Document);
            ProjectLoadResult back = ProjectFile.Load(path);
            Check("Save → Load → JSON aynı", back.Success && back.Document.ToJson() == s.Document.ToJson());
            byte[] raw = File.ReadAllBytes(path);
            Check("dosya BOM'suz UTF-8", !(raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF));
            Check("ilk kayıtta .tmp ve .bak yok", !File.Exists(path + ".tmp") && !File.Exists(path + ".bak"));

            Run(s, "addMarker", "{\"atMs\":4000}");
            ProjectFile.Save(path, s.Document);
            Check("var olan dosyaya Save → .bak oluştu", File.Exists(path + ".bak") && !File.Exists(path + ".tmp"));
            Check(".bak eski hâli tutuyor (1 işaret), dosya yeni (2 işaret)",
                ProjectFile.Load(path + ".bak").Document.Markers.Count == 1 && ProjectFile.Load(path).Document.Markers.Count == 2);

            // Bozuk belge: aynı kimliği iki öğeye vererek
            string goodText = File.ReadAllText(path);
            ProjectDocument corrupt = s.Snapshot();
            corrupt.EffectsTrack.Items[1].Id = corrupt.EffectsTrack.Items[0].Id;
            bool threw = false;
            try { ProjectFile.Save(path, corrupt); }
            catch (ProjectFileException ex) { threw = ex.Errors.Count > 0; }
            Check("bozuk belge Save'de hata verdi", threw);
            Check("hedef dosya ESKİ hâlinde", File.ReadAllText(path) == goodText);
            Check(".tmp silindi", !File.Exists(path + ".tmp"));

            ProjectLoadResult missing = ProjectFile.Load(Path.Combine(_outDir, "yok.vfxproj"));
            Check("olmayan dosya Load → NOT_FOUND", !missing.Success && missing.Errors[0].Code == "NOT_FOUND");
        }

        private static void T15_Snapshot()
        {
            Section("15) Snapshot");
            EditorSession s = DescribeSession();
            ProjectDocument snap = s.Snapshot();
            string snapJson = snap.ToJson();
            Run(s, "setParam", "{\"id\":\"fx_1\",\"name\":\"amplitude\",\"value\":77}");
            Run(s, "removeItem", "{\"id\":\"fx_2\"}");
            Check("session değişti", s.Document.ToJson() != snapJson);
            Check("snapshot DEĞİŞMEDİ", snap.ToJson() == snapJson);
            Check("snapshot ayrı nesne", !ReferenceEquals(snap, s.Document) && !ReferenceEquals(snap.EffectsTrack.Items[0].Params, s.Document.EffectsTrack.Items[0].Params));
        }

        private static void T16_LlmScenario()
        {
            Section("16) LLM senaryosu (tek seferde JSON)");
            EditorSession s = NewSession();
            string json = "[{\"command\":\"setMedia\",\"args\":{\"path\":\"demo.mp4\",\"fps\":\"30/1\",\"durationMs\":10000,\"width\":1280,\"height\":720}},"
                + "{\"command\":\"addMarker\",\"args\":{\"atMs\":2000,\"label\":\"vuruş\"}},"
                + "{\"command\":\"placePack\",\"args\":{\"atMs\":2000,\"items\":[{\"effect\":\"shake\",\"offsetMs\":0,\"params\":{\"amplitude\":24},\"seed\":11},"
                + "{\"effect\":\"flash\",\"offsetMs\":0,\"seed\":12}]}}]";
            CommandResult r = s.Execute(json);
            Check("Execute(string) Ok", r.Ok, r.ToJson());
            Check("CreatedIds mk_1, fx_1, fx_2", string.Join(",", r.CreatedIds) == "mk_1,fx_1,fx_2", string.Join(",", r.CreatedIds));
            string expected =
                "Proje · v2 · 30/1 fps · tuval 1280x720 #000000 · medya: demo.mp4 (10.000 sn, 1280x720)\n" +
                "İzler (alttan üste, 2):\n" +
                "  1. trk_v2 video\n" +
                "     cl_1 md_1 0.000–10.000 sn  kaynak 0.000–10.000 hız=1\n" +
                "  2. trk_1 effects (2 efekt)\n" +
                "Efekt zinciri (2):\n" +
                "  1. fx_1 shake      2.000–2.340 sn  amplitude=24 frequency=14  int=1 mix=1 seed=11\n" +
                "  2. fx_2 flash      2.000–2.283 sn  strength=0.85 color=#FFF2C0 shape=0(Tam ekran) cx=0.5 cy=0.5  int=1 mix=1 seed=12\n" +
                "  shake → gelişmiş: frequency · stil: Titrek, Deprem, Yumruk, Hafif el\n" +
                "  flash → seçim shape=[0=Tam ekran|1=Işınsal|2=Yatay şerit] · gelişmiş: cx, cy · tutamak: point(cx,cy) · stil: Beyaz flaş, Sıcak patlama, Şerit tarama, Yumuşak parıltı\n" +
                "Gruplar (1):\n" +
                "  gr_1: fx_1, fx_2\n" +
                "İşaretler (1):\n" +
                "  mk_1 2.000 sn \"vuruş\"";
            Console.WriteLine(s.DescribeProject());
            Check("DescribeProject beklenen metinle birebir", s.DescribeProject() == expected);
            CommandResult single = s.Execute("{\"command\":\"addMarker\",\"args\":{\"atMs\":3000}}");
            Check("tek komut nesnesi de çalışır", single.Ok && single.CreatedIds[0] == "mk_2");
            CommandResult noCmd = s.Execute("{\"args\":{}}");
            Check("'command' eksik → MISSING_ARG", !noCmd.Ok && noCmd.Errors[0].Code == "MISSING_ARG");
        }

        private static void T17_Catalog()
        {
            Section("17) Efekt kataloğu");
            string json = EffectCatalog.ToJson(new BuiltInEffectSource());
            JArray arr = JArray.Parse(json);
            Check("en az 16 efekt", arr.Count >= 16, "sayı " + arr.Count);
            Check("her birinde params ve description", arr.All(e => e["params"] is JArray && ((JArray)e["params"]).Count > 0 && !string.IsNullOrWhiteSpace((string)e["description"])));
            Check("16 yerleşik kod listede", new[] { "shake", "flash", "rgbsplit", "zoompunch", "exposure", "colorgrade", "hueshift", "mono", "invert", "blockglitch", "scanline", "wave", "vignette", "pixelate", "filmgrain", "letterbox" }.All(c => arr.Any(e => (string)e["code"] == c)));

            var composite = new CompositeEffectSource(new BuiltInEffectSource(), new UserEffectSource(new MyProject.Effects.EffectDescriptor[0]));
            Check("Composite: Resolve ve Codes", composite.Resolve("shake") != null && composite.Resolve("user/x") == null && composite.Codes.Count == arr.Count);
        }

        private static void T18_ResultJson()
        {
            Section("18) CommandResult.ToJson");
            EditorSession s = NewSession();
            CommandResult ok = Run(s, "addMarker", "{\"atMs\":10}");
            CommandResult bad = Run(s, "addEffect", "{\"effect\":\"shak\",\"startMs\":-1}");
            JObject o1 = JObject.Parse(ok.ToJson()), o2 = JObject.Parse(bad.ToJson());
            Check("başarılı sonuç serileşti", (bool)o1["ok"] && (string)o1["createdIds"][0] == "mk_1" && (long)o1["revision"] == 1);
            Check("hatalı sonuç serileşti (code/message/hint/path)", !(bool)o2["ok"] && ((JArray)o2["errors"]).Count >= 1 && o2["errors"][0]["code"] != null && o2["errors"][0]["message"] != null);
            Console.WriteLine(bad.ToJson());
        }

        private static void T20_SourcePathAndReplace()
        {
            Section("20) media.sourcePath + ReplaceDocument (G26)");

            // sourcePath gidiş-dönüş (JSON ve dosya)
            EditorSession s = NewSession();
            CommandResult sm = Run(s, "setMedia", "{\"path\":\"C:\\\\cache\\\\w.mp4\",\"sourcePath\":\"C:\\\\videolar\\\\klip.mp4\",\"fps\":\"30/1\",\"durationMs\":5000,\"width\":1280,\"height\":720}");
            Check("setMedia sourcePath kabul edildi", sm.Ok, string.Join("; ", sm.Errors));
            Check("belgede Media.SourcePath = orijinal", s.Document.Media != null && s.Document.Media.SourcePath == @"C:\videolar\klip.mp4");
            string json = s.Document.ToJson();
            Check("JSON'da media[0].sourcePath yazılı", JObject.Parse(json)["media"][0]["sourcePath"].ToString() == @"C:\videolar\klip.mp4");
            ProjectLoadResult back = ProjectDocument.Parse(json);
            Check("sourcePath gidiş-dönüş: Parse → ToJson bayt bayt aynı", back.Success && back.Document.ToJson() == json && back.Document.Media.SourcePath == @"C:\videolar\klip.mp4");
            string file = Path.Combine(_outDir, "kaynakli.vfxproj");
            ProjectFile.Save(file, s.Document);
            ProjectLoadResult fromFile = ProjectFile.Load(file);
            Check("dosya gidiş-dönüş: sourcePath korunur", fromFile.Success && fromFile.Document.Media.SourcePath == @"C:\videolar\klip.mp4");

            // sourcePath'siz ESKİ JSON aynen açılır (şema sürümü 1 kalır)
            string old = "{\"schemaVersion\":1,\"fps\":\"30/1\",\"media\":{\"path\":\"C:\\\\v\\\\a.mp4\",\"durationMs\":4000,\"width\":640,\"height\":360},"
                       + "\"tracks\":[{\"id\":\"trk_1\",\"kind\":\"effects\",\"items\":[" + Item("fx_1", 100) + "]}],\"markers\":[],\"idCounters\":{\"fx\":1,\"mk\":0}}";
            ProjectLoadResult o = ProjectDocument.Parse(old);
            Check("sourcePath'siz eski JSON açılıyor, SourcePath = null, uyarı yok", o.Success && o.Document.Media.SourcePath == null && o.Warnings.Count == 0,
                string.Join("; ", o.Errors) + " | " + string.Join("; ", o.Warnings));
            Check("eski JSON yükseltilip yazılınca sourcePath alanı yok, schemaVersion 2", o.Success && !o.Document.ToJson().Contains("\"sourcePath\"") && o.Document.SchemaVersion == 2);
            CommandResult noSrc = Run(NewSession(), "setMedia", "{\"path\":\"a.mp4\",\"fps\":\"30/1\",\"durationMs\":1000,\"width\":2,\"height\":2}");
            Check("setMedia sourcePath'siz de geçerli (isteğe bağlı)", noSrc.Ok);
            ExpectError(NewSession(), "setMedia sourcePath sayı → BAD_TYPE", "setMedia",
                "{\"path\":\"a.mp4\",\"sourcePath\":5,\"fps\":\"30/1\",\"durationMs\":1000,\"width\":2,\"height\":2}", "BAD_TYPE", null, "sourcePath");
            JToken schema = JArray.Parse(CommandRegistry.ToJson()).First(c => (string)c["name"] == "setMedia")["argsSchema"];
            Check("setMedia şemasında sourcePath açıklamalı ve zorunlu değil",
                schema["properties"]["sourcePath"] != null && !string.IsNullOrWhiteSpace((string)schema["properties"]["sourcePath"]["description"])
                && !((JArray)schema["required"]).Any(t => (string)t == "sourcePath"));

            // ReplaceDocument: tek geri alma adımı, Redo, Changed olayı
            EditorSession r = NewSession();
            Run(r, "setMedia", "{\"path\":\"a.mp4\",\"fps\":\"30/1\",\"durationMs\":10000,\"width\":1280,\"height\":720}"); Tick(2000);
            Run(r, "addEffect", "{\"effect\":\"shake\",\"startMs\":100,\"seed\":3}"); Tick(2000);
            string before = r.Document.ToJson();
            int undoDepth = 0;
            EditorSession probe = NewSession(ProjectDocument.Parse(before).Document);
            ProjectDocument external = ProjectDocument.Parse(before).Document;
            external.EffectsTrack.Items.Clear();
            external.Markers.Add(new Marker { Id = "mk_1", AtMs = 1234, Label = "dış" });
            external.IdCounters["mk"] = 1;
            string externalJson = external.ToJson();
            var events = new List<string>();
            r.Changed += (x, e) => events.Add(e.Reason);
            long rev = r.Revision;
            r.ReplaceDocument(external, "dış değişiklik");
            external.Markers.Clear();   // çağıranın nesnesi sonradan değişse de belge etkilenmez (derin kopya)
            Check("ReplaceDocument: belge = verilen belge", r.Document.ToJson() == externalJson);
            Check("ReplaceDocument: Changed('dış değişiklik') + revision +1", events.Count == 1 && events[0] == "dış değişiklik" && r.Revision == rev + 1);
            Check("ReplaceDocument: verilen nesne kopyalandı", r.Document.Markers.Count == 1);
            Check("tek Undo → önceki belge", r.Undo() && r.Document.ToJson() == before);
            Check("Redo → dış belge yeniden", r.Redo() && r.Document.ToJson() == externalJson && !r.CanRedo);
            while (r.CanUndo) { r.Undo(); undoDepth++; }
            Check("geçmiş: setMedia + addEffect + replace = 3 adım", undoDepth == 3, "adım " + undoDepth);
            r.Redo(); r.Redo(); r.Redo();
            Run(r, "addMarker", "{\"atMs\":5}");
            Check("ReplaceDocument sonrası komutlar çalışır (kimlik sayacı belgeden: mk_2)", r.Document.FindMarker("mk_2") != null);

            // ResetDocument: geçmiş silinir (Aç / Yeni)
            r.ResetDocument(ProjectDocument.Parse(before).Document, "open");
            Check("ResetDocument: belge değişti, geri alma/yineleme geçmişi boş", r.Document.ToJson() == before && !r.CanUndo && !r.CanRedo);
            Check("probe oturumu etkilenmedi", probe.Document.ToJson() == before);
        }

        private static void T19_Performance()
        {
            Section("Başarım: 50 öğeli belgede komut başına süre");
            EditorSession s = NewSession();
            for (int i = 0; i < 50; i++) Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":" + (i * 10) + "}");
            const int n = 200;
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < n; i++) { Tick(2000); Run(s, "setParam", "{\"id\":\"fx_25\",\"name\":\"amplitude\",\"value\":" + (i % 80) + "}"); }
            sw.Stop();
            double perCommand = sw.Elapsed.TotalMilliseconds / n;
            sw.Restart();
            int undos = 0;
            while (s.CanUndo && undos < n) { s.Undo(); undos++; }
            sw.Stop();
            double perUndo = sw.Elapsed.TotalMilliseconds / Math.Max(1, undos);
            Console.WriteLine("Execute: " + perCommand.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " ms/komut; Undo: "
                + perUndo.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " ms/adım (hedef < 5 ms)");
            Check("Execute < 5 ms/komut", perCommand < 5.0, perCommand.ToString("F2"));
            Check("Undo < 5 ms/adım", perUndo < 5.0, perUndo.ToString("F2"));
        }
    }
}
