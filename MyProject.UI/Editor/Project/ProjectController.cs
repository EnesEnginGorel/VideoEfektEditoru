using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Engine;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI.Settings;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Project
{
    /// <summary>Kalmış bir otomatik kayıt dosyası (kurtarma önerisi).</summary>
    public sealed class RecoveryCandidate
    {
        public string Path { get; internal set; }
        /// <summary>Projenin adı (dosya adındaki kısa kimlik çıkarılmış).</summary>
        public string Name { get; internal set; }
        /// <summary>Yerel saat.</summary>
        public DateTime SavedAt { get; internal set; }
    }

    /// <summary>
    /// Editörün proje dosyası iş akışı: Yeni / Aç / Kaydet / Farklı Kaydet, son projeler, kaydedilmemiş değişiklik (kirli) durumu,
    /// otomatik kayıt + kurtarma ve açık proje dosyasının DIŞARIDAN değişince canlı yüklenmesi (dosya = API: vfxcli, MCP, LLM yazar,
    /// editör görür). Form yalnız bunu bağlar; buradaki her belge değişikliği EditorSession üzerinden gider.
    ///
    /// Kirli durum: belgenin JSON'u son kaydedilen/yüklenen JSON'dan farklı mı (Revision değil: Geri Al ile kayıtlı hâle
    /// dönülünce yıldız da kalkar). Tek iş parçacığı: yalnız UI iş parçacığından çağrılır; dosya izleyicinin olayları
    /// havuz iş parçacığında gelir ve BeginInvoke ile UI'ya taşınır.
    /// </summary>
    public sealed class ProjectController : IDisposable
    {
        public const string Extension = ".vfxproj";
        public static string AppTitle { get { return UiText.T("project.appTitle"); } }
        private static string UntitledName { get { return UiText.T("project.untitled"); } }
        private const int DefaultAutosaveIntervalMs = 60000;   // otomatik kayıt aralığı: 60 sn (en geç bu kadar sürede dosya güncel)
        private const int DefaultQuietSaveDelayMs = 3000;      // son değişiklikten bu kadar sonra dosyaya sessiz kayıt
        private const int ThumbnailMinIntervalMs = 10000;      // küçük resim en sık 10 sn'de bir
        private const int RecoveryDays = 7;                    // bundan eski otomatik kayıtlar önerilmez
        private const int ExternalDebounceMs = 300;            // art arda gelen dosya olaylarını tek yüklemeye indirir
        private const int LockedRetryCount = 3;                // dosya kilitliyse kaç kez denenir
        private const int LockedRetryDelayMs = 200;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly EditorSession _session;
        private readonly Control _owner;
        private readonly Func<string, Task<ImportResult>> _importVideo;
        private readonly Action<string, bool> _status;
        private readonly Timer _autosaveTimer = new Timer();
        private readonly Timer _debounceTimer = new Timer { Interval = ExternalDebounceMs };
        private readonly Timer _quietTimer = new Timer { Interval = DefaultQuietSaveDelayMs };
        private readonly string _autosaveId = Guid.NewGuid().ToString("N").Substring(0, 8);

        private string _filePath;
        private string _untitledName;          // kurtarılan projenin adı (dosyası yok)
        private string _savedJson;             // son kaydedilen/yüklenen belge; null = hiç kaydedilmedi ama kirli say
        private bool _dirty;
        private string _ownWriteHash;          // kendi yazdığımız içeriğin SHA-256'sı: izleyici bunu görünce yok sayar
        private string _lastExternalHash;      // son incelenen dış içerik: aynı içerik için iki kez sorulmaz/hata yazılmaz
        private FileSystemWatcher _watcher;
        private bool _checking;                // dış değişiklik incelemesi sürüyor (await sırasında yeni olay gelirse sonra yeniden bak)
        private bool _checkAgain;
        private long _autosavedRevision = -1;
        private string _autosaveFile;          // en son yazılan otomatik kayıt dosyası (ad değişince eskisi silinir)
        private bool _disposed;
        private UserProject _record;           // Projelerim kaydı (yoksa null: katalog kapalı ya da dosya listede değil)
        private DateTime _lastThumbUtc = DateTime.MinValue;
        private bool _thumbBusy;

        public ProjectController(EditorSession session, Control owner, Func<string, Task<ImportResult>> importVideo,
            Action<string, bool> status, IProjectDialogs dialogs)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (owner == null) throw new ArgumentNullException("owner");
            _session = session;
            _owner = owner;
            _importVideo = importVideo;
            _status = status ?? ((t, e) => { });
            Dialogs = dialogs ?? new ProjectDialogs(owner);
            _savedJson = session.Document.ToJson();   // boş editör kirli değildir

            _session.Changed += OnSessionChanged;
            _autosaveTimer.Interval = DefaultAutosaveIntervalMs;
            _autosaveTimer.Tick += (s, e) => AutosaveNow();
            _autosaveTimer.Start();
            _quietTimer.Tick += (s, e) =>
            {
                _quietTimer.Stop();
                if (!_disposed && _dirty && CanSaveSilently) SaveSilently();
            };
            _debounceTimer.Tick += async (s, e) =>
            {
                _debounceTimer.Stop();
                await CheckExternalChangeAsync();
            };
        }

        /// <summary>Kullanıcıya sorulan her şey (testte sahte verilir).</summary>
        public IProjectDialogs Dialogs { get; set; }

        /// <summary>Test için: null değilse otomatik kayıtlar buraya yazılır (gerçek %LOCALAPPDATA%'ya dokunulmasın).</summary>
        public static string AutosaveDirectoryOverride { get; set; }

        /// <summary>%LOCALAPPDATA%\VideoEfektEditoru\autosave.</summary>
        public static string AutosaveDirectory
        {
            get
            {
                if (!string.IsNullOrEmpty(AutosaveDirectoryOverride)) return AutosaveDirectoryOverride;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoEfektEditoru", "autosave");
            }
        }

        /// <summary>Belgeler\Video Efekt Projeleri: ilk kaydın varsayılan klasörü.</summary>
        public static string DefaultProjectDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Video Efekt Projeleri"); }
        }

        /// <summary>Açık proje dosyası (hiç kaydedilmediyse null).</summary>
        public string FilePath { get { return _filePath; } }
        public bool IsDirty { get { return _dirty; } }

        /// <summary>Dosya adı (uzantısız); kaydedilmemişse kurtarılan ad ya da videonun adı; o da yoksa "Adsız proje".</summary>
        public string ProjectName
        {
            get
            {
                if (_record != null) return _record.Name;   // Projelerim'deki ad (dosya adından bağımsız)
                if (_filePath != null) return Path.GetFileNameWithoutExtension(_filePath);
                if (_untitledName != null) return _untitledName;
                MediaRef m = _session.Document.Media;
                string video = m == null ? null : (m.SourcePath ?? m.Path);
                return string.IsNullOrEmpty(video) ? UntitledName : Path.GetFileNameWithoutExtension(video);
            }
        }

        /// <summary>Pencere başlığı: "&lt;proje adı&gt;* — Video Efekt Editörü" (* = kaydedilmemiş değişiklik).</summary>
        public string Title { get { return ProjectName + (_dirty ? "*" : "") + " — " + AppTitle; } }

        /// <summary>Otomatik kayıt aralığı (ms). Varsayılan 60 sn; testte kısaltılır.</summary>
        public int AutosaveIntervalMs
        {
            get { return _autosaveTimer.Interval; }
            set { _autosaveTimer.Interval = Math.Max(1, value); }
        }

        // ---------------------------------------------------------------- Projelerim bağlantısı ve sessiz kayıt

        /// <summary>Projelerim servisi (null = katalog kapalı: testlerde / oturumsuz). Oturum yoksa da kullanılmaz.</summary>
        public ProjectService Catalog { get; set; }

        /// <summary>Bu proje Projelerim'deki hangi kayıt (yoksa null).</summary>
        public UserProject Record { get { return _record; } }

        /// <summary>Kaydet'ten sonra küçük resim çizen işlev: (belge anlık görüntüsü, ms, png yolu) → başarılı mı. Arka plan iş parçacığında çağrılır.</summary>
        public Func<ProjectDocument, long, string, bool> ThumbnailRenderer { get; set; }

        /// <summary>Küçük resmin çizileceği an için oynatma kafası (ms); verilmezse 1. sn.</summary>
        public Func<long> PlayheadMs { get; set; }

        /// <summary>Proje açılınca editörün bıraktığı yeri (oynatma kafası, ms) geri koyar. Video hazırsa çağrılır.</summary>
        public Action<long> RestorePlayhead { get; set; }

        /// <summary>Başarılı kayıt sayısı (test: 1 tık = 1 kayıt).</summary>
        public int SaveCount { get; private set; }

        /// <summary>Son küçük resim işi (test beklesin diye).</summary>
        public Task LastThumbnailTask { get; private set; }

        /// <summary>Son değişiklikten bu kadar ms sonra dosyaya sessiz kayıt (varsayılan 3000; testte kısaltılır).</summary>
        public int QuietSaveDelayMs
        {
            get { return _quietTimer.Interval; }
            set { _quietTimer.Interval = Math.Max(1, value); }
        }

        /// <summary>false ise dosyalı projeler de eski gibi davranır (kapanışta sorar, 3 sn kaydı yok).</summary>
        public bool SilentSaveEnabled { get; set; } = true;

        /// <summary>Proje dosyası var ve sessiz kayıt açık: değişiklikler sormadan dosyaya yazılır.</summary>
        public bool CanSaveSilently { get { return SilentSaveEnabled && _filePath != null; } }

        /// <summary>Sormadan, hata penceresi açmadan dosyaya kaydeder (durum çubuğuna yazar). Dönüş: başarılı mı.</summary>
        public bool SaveSilently()
        {
            if (!CanSaveSilently) return false;
            return SaveCore(_filePath, true);
        }

        /// <summary>Oynatma kafasını &lt;proje&gt;.view.json dosyasına yazar (belgenin parçası değil: yıldız yakmaz). Dosyalı proje değilse yapmaz.</summary>
        public void SaveViewState()
        {
            if (_filePath == null || PlayheadMs == null) return;
            try
            {
                var obj = new JObject { ["schemaVersion"] = 1, ["playheadMs"] = PlayheadMs() };
                File.WriteAllText(ProjectService.ViewStatePathFor(_filePath), obj.ToString(Newtonsoft.Json.Formatting.Indented), Utf8NoBom);
            }
            catch (Exception) { }   // kaldığın yer en iyi çaba: yazılamazsa proje yine açılır
        }

        private long? ReadViewState(string fullPath)
        {
            try
            {
                string p = ProjectService.ViewStatePathFor(fullPath);
                if (!File.Exists(p)) return null;
                JToken t = JObject.Parse(File.ReadAllText(p, Utf8NoBom))["playheadMs"];
                return t != null && t.Type == JTokenType.Integer ? (long?)t : null;
            }
            catch (Exception) { return null; }
        }

        private bool CatalogUsable { get { return Catalog != null && CurrentSession.UserId.HasValue; } }

        /// <summary>Projeyi yeniden adlandırır (Projelerim kaydı varsa). Başlık ve araç şeridi yeni adı gösterir.</summary>
        public Result Rename(string newName)
        {
            if (_record == null || !CatalogUsable)
                return Result.Fail(UiText.T("project.notInCatalog"));
            Result r = Catalog.Rename(_record.ProjectId, newName);
            if (!r.Success) return r;
            _record.Name = (newName ?? string.Empty).Trim();
            RaiseState();
            return r;
        }

        /// <summary>Bu dosya Projelerim'de yoksa ekler (aynı kullanıcıda ad çakışırsa "Ad (2)"), varsa onu alır; açıldı diye işaretler.</summary>
        private void AttachRecord(string fullPath)
        {
            _record = null;
            if (!CatalogUsable) return;
            try
            {
                DataResult<UserProject> found = Catalog.GetByPath(fullPath);
                UserProject rec = found.Success ? found.Data : null;
                if (rec == null)
                {
                    string name = Catalog.SuggestFreeName(Path.GetFileNameWithoutExtension(fullPath));
                    DataResult<UserProject> created = Catalog.Create(name, fullPath);
                    rec = created.Success ? created.Data : null;
                }
                _record = rec;
                if (rec != null) Catalog.Touch(rec.ProjectId);
            }
            catch (Exception ex)
            {
                _status(UiText.F("project.catalogFailed", ex.Message), true);
            }
        }

        /// <summary>Kaydedilince: süre/tuval Projelerim'e yazılır, küçük resim (en çok 10 sn'de bir) arka planda yenilenir.</summary>
        private void AfterSaved(string fullPath, ProjectDocument doc)
        {
            if (!CatalogUsable) return;
            try
            {
                if (_record == null || !string.Equals(_record.FilePath, fullPath, StringComparison.OrdinalIgnoreCase)) AttachRecord(fullPath);
                if (_record == null) return;
                int? duration = doc.Media == null ? (int?)null : (int)Math.Min(int.MaxValue, MyProject.Engine.Render.RenderService.ProjectLengthMs(doc));
                Catalog.UpdateInfo(_record.ProjectId, duration, doc.Canvas.Width, doc.Canvas.Height, null);
                _record.DurationMs = duration;
                _record.CanvasWidth = doc.Canvas.Width;
                _record.CanvasHeight = doc.Canvas.Height;
                RequestThumbnail(fullPath, doc, duration);
            }
            catch (Exception ex)
            {
                _status(UiText.F("project.catalogFailed", ex.Message), true);
            }
        }

        private void RequestThumbnail(string fullPath, ProjectDocument doc, int? duration)
        {
            Func<ProjectDocument, long, string, bool> render = ThumbnailRenderer;
            if (render == null || _record == null || doc.Media == null || _thumbBusy) return;
            string thumb = ProjectService.ThumbnailPathFor(fullPath);
            bool fresh = (DateTime.UtcNow - _lastThumbUtc).TotalMilliseconds < ThumbnailMinIntervalMs && File.Exists(thumb);
            if (fresh) return;

            long at = PlayheadMs != null ? PlayheadMs() : 1000;
            long last = Math.Max(0, MyProject.Engine.Render.RenderService.ProjectLengthMs(doc) - 1);
            at = Math.Max(0, Math.Min(at, last));
            int id = _record.ProjectId;
            int width = doc.Canvas.Width, height = doc.Canvas.Height;
            _thumbBusy = true;
            LastThumbnailTask = Task.Run(() =>
            {
                string tmp = thumb + ".part.png";
                try
                {
                    if (!render(doc, at, tmp) || !File.Exists(tmp)) return false;
                    if (File.Exists(thumb)) File.Delete(thumb);
                    File.Move(tmp, thumb);
                    return true;
                }
                catch (Exception) { return false; }
                finally { TryDelete(tmp); }
            }).ContinueWith(t =>
            {
                bool ok = !t.IsFaulted && t.Result;
                ToUi(() =>
                {
                    _thumbBusy = false;
                    _lastThumbUtc = DateTime.UtcNow;
                    if (!ok || !CatalogUsable) return;
                    try
                    {
                        Catalog.UpdateInfo(id, duration, width, height, thumb);
                        if (_record != null && _record.ProjectId == id) _record.ThumbnailPath = thumb;
                    }
                    catch (Exception) { }
                });
            });
        }

        /// <summary>Bu editörün otomatik kayıt dosyası (henüz yazılmadıysa da yolu).</summary>
        public string AutosavePath
        {
            get { return Path.Combine(AutosaveDirectory, SafeFileName(ProjectName) + "_" + _autosaveId + Extension); }
        }

        // Tanı/test sayaçları
        /// <summary>Dışarıdan gelen değişikliğin belgeye yüklendiği sayı.</summary>
        public int ExternalLoadCount { get; private set; }
        /// <summary>Dosya izleyicisinin tetiklediği inceleme sayısı (kendi kaydımız dahil).</summary>
        public int ExternalCheckCount { get; private set; }
        /// <summary>Son Kaydet'in süresi (ms).</summary>
        public long LastSaveMs { get; private set; }

        /// <summary>Başlık/kirli durum/dosya yolu değişti.</summary>
        public event EventHandler StateChanged;

        // ---------------------------------------------------------------- Kirli durum

        private void OnSessionChanged(object sender, DocumentChangedEventArgs e)
        {
            UpdateDirty();
            if (_dirty && CanSaveSilently)
            {
                _quietTimer.Stop();   // 3 sn sessizlik sayacı her değişiklikte baştan
                _quietTimer.Start();
            }
        }

        private void UpdateDirty()
        {
            bool dirty = _savedJson == null || _session.Document.ToJson() != _savedJson;
            if (dirty == _dirty) return;
            _dirty = dirty;
            RaiseState();
        }

        private void MarkSaved(string json)
        {
            _savedJson = json;
            _dirty = false;
            UpdateDirty();
            RaiseState();
        }

        private void RaiseState()
        {
            var h = StateChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>
        /// Kaydedilmemiş değişiklik varsa "Kaydet / Kaydetme / İptal" sorar. true = devam edilebilir (kaydedildi ya da atıldı ya da
        /// zaten temizdi); false = kullanıcı vazgeçti ya da kayıt başarısız.
        /// </summary>
        public bool ConfirmDiscard()
        {
            if (!_dirty) return true;
            if (CanSaveSilently && SaveSilently()) return true;   // dosyalı proje: CapCut gibi sormadan kaydet
            switch (Dialogs.AskSaveChanges(ProjectName))
            {
                case SaveChangesAnswer.Save: return Save();
                case SaveChangesAnswer.Discard: return true;
                default: return false;
            }
        }

        // ---------------------------------------------------------------- Yeni / Kaydet

        /// <summary>Boş projeye geçer (önce kaydedilmemiş değişiklik sorulur). Geri alma geçmişi silinir.</summary>
        public bool New()
        {
            if (!ConfirmDiscard()) return false;
            DeleteAutosave();
            ProjectDocument empty = ProjectDocument.CreateEmpty(new FrameRate(30, 1));
            _record = null;
            SetFile(null);
            _untitledName = null;
            _savedJson = empty.ToJson();
            _session.ResetDocument(empty, "new");
            MarkSaved(_savedJson);
            _status(UiText.T("project.newProject"), false);
            return true;
        }

        /// <summary>Dosyası varsa üstüne yazar; yoksa Farklı Kaydet gibi davranır. Başarılıysa true.</summary>
        public bool Save()
        {
            return _filePath == null ? SaveAs() : SaveTo(_filePath);
        }

        /// <summary>Yeni yol sorar (varsayılan ad: projenin/videonun adı, klasör: Belgeler\Video Efekt Projeleri).</summary>
        public bool SaveAs()
        {
            string dir = _filePath != null ? Path.GetDirectoryName(_filePath) : DefaultProjectDirectory;
            try { Directory.CreateDirectory(dir); }
            catch (Exception) { dir = null; }   // Belgeler'e yazılamıyorsa seçici kendi varsayılanını açar
            string path = Dialogs.PickSavePath(SafeFileName(ProjectName), dir);
            if (string.IsNullOrEmpty(path)) return false;
            if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) path += Extension;
            return SaveTo(path);
        }

        /// <summary>Belgeyi verilen yola atomik yazar (ProjectFile.Save). Başarılıysa true; hata kullanıcıya gösterilir.</summary>
        public bool SaveTo(string path)
        {
            return SaveCore(path, false);
        }

        /// <summary>silent=true: hata penceresi açılmaz (durum çubuğu yeter), başarıda "Otomatik kaydedildi".</summary>
        private bool SaveCore(string path, bool silent)
        {
            var sw = Stopwatch.StartNew();
            string full = Path.GetFullPath(path);
            ProjectDocument doc = _session.Snapshot();
            string json = doc.ToJson();
            // İzleyici kendi yazımımızı görecek: içeriğin özeti önceden bilinsin (olay BeginInvoke ile bu çağrıdan SONRA işlenir)
            string previousHash = _ownWriteHash;
            _ownWriteHash = Sha256(Utf8NoBom.GetBytes(json));
            try
            {
                ProjectFile.Save(full, doc);
            }
            catch (Exception ex)
            {
                _ownWriteHash = previousHash;
                string detail = ex is ProjectFileException ? ex.Message : ex.Message + UiText.T("project.writeHint");
                _status(UiText.F("project.saveFailedStatus", detail), true);
                if (silent) return false;
                Dialogs.ShowError(UiText.T("project.saveFailedTitle"), UiText.F("project.saveFailedMessage", detail));
                return false;
            }
            TryDelete(full + ".bak");   // ProjectFile.Save'in yedeği: kayıt doğrulandı, yan dosya kalmasın
            _lastExternalHash = _ownWriteHash;
            SetFile(full);
            _untitledName = null;
            DeleteAutosave();
            MarkSaved(json);
            UserSettings.AddRecentProject(full);
            LastSaveMs = sw.ElapsedMilliseconds;
            SaveCount++;
            SaveViewState();
            AfterSaved(full, doc);
            _status(silent ? UiText.F("project.autoSaved", DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)) : UiText.F("project.saved", full), false);
            return true;
        }

        // ---------------------------------------------------------------- Aç

        /// <summary>Aç… (Ctrl+O): önce kaydedilmemiş değişiklik sorulur, sonra dosya seçici.</summary>
        public Task<bool> OpenAsync()
        {
            if (!ConfirmDiscard()) return Task.FromResult(false);
            string initial = _filePath != null ? Path.GetDirectoryName(_filePath) : DefaultProjectDirectory;
            string path = Dialogs.PickOpenPath(initial);
            if (string.IsNullOrEmpty(path)) return Task.FromResult(false);
            return OpenPathAsync(path, false);
        }

        /// <summary>Verilen projeyi açar (son projeler, sürükle-bırak). confirmed=false ise önce kaydedilmemiş değişiklik sorulur.</summary>
        public async Task<bool> OpenPathAsync(string path, bool confirmed = false)
        {
            if (!confirmed && !ConfirmDiscard()) return false;
            string full = Path.GetFullPath(path);
            ProjectLoadResult r = ProjectFile.Load(full);
            if (!r.Success)
            {
                string text = DescribeErrors(r.Errors);
                _status(UiText.F("project.openFailedStatus", (r.Errors.Count > 0 ? EngineText.Message(r.Errors[0]) : UiText.T("proxy.unknownError"))), true);
                Dialogs.ShowError(UiText.T("project.openFailedTitle"), UiText.F("project.openFailedMessage", Path.GetFileName(full), text));
                if (r.Errors.Any(e => e.Code == ErrorCodes.NotFound)) UserSettings.RemoveRecentProject(full);
                return false;
            }

            DeleteAutosave();
            string json = r.Document.ToJson();
            SetFile(full);
            _untitledName = null;
            _lastExternalHash = HashOfFile(full);
            _savedJson = json;
            AttachRecord(full);
            _session.ResetDocument(r.Document, "open");
            MarkSaved(json);
            UserSettings.AddRecentProject(full);
            string warn = r.Warnings.Count > 0 ? UiText.F("project.warningSuffix", EngineText.Warnings(r)[0]) : "";
            _status(UiText.F("project.opened", full, warn), r.Warnings.Count > 0);
            await EnsureMediaAsync(Path.GetDirectoryName(full), true);
            long? at = ReadViewState(full);
            if (at.HasValue && RestorePlayhead != null && !_disposed) RestorePlayhead(at.Value);   // kaldığın yerden devam
            return true;
        }

        /// <summary>Son projeler listesindeki öğe: dosyası yoksa listeden çıkarılır.</summary>
        public async Task<bool> OpenRecentAsync(string path)
        {
            if (!File.Exists(path))
            {
                UserSettings.RemoveRecentProject(path);
                _status(UiText.F("project.recentMissing", Path.GetFileName(path)), true);
                return false;
            }
            return await OpenPathAsync(path);
        }

        /// <summary>Son projeler (en yenisi başta, en çok 8).</summary>
        public IList<string> RecentProjects
        {
            get
            {
                if (CatalogUsable)
                {
                    try { return Catalog.ListMine().Take(UserSettings.MaxRecentProjects).Select(p => p.FilePath).ToList(); }
                    catch (Exception) { }   // veritabanı yoksa bilgisayardaki listeye düş
                }
                return UserSettings.LoadRecentProjects();
            }
        }

        /// <summary>
        /// Belgenin videosu (çalışma kopyası) diskte yoksa bağlar: 1) media.sourcePath'ten yeniden içe aktar, 2) proje klasöründe
        /// aynı adlı dosya, 3) "videoyu bul…" seçicisi (allowPicker). Bulunan video setMedia ile yazılır (tek geri alma adımı).
        /// </summary>
        private async Task EnsureMediaAsync(string projectDir, bool allowPicker)
        {
            MediaRef m = _session.Document.Media;
            if (m == null || string.IsNullOrEmpty(m.Path) || File.Exists(m.Path)) return;

            string source = null;
            string how = null;
            if (!string.IsNullOrEmpty(m.SourcePath) && File.Exists(m.SourcePath))
            {
                source = m.SourcePath;
                how = UiText.T("project.rebuiltFromOriginal");
            }
            if (source == null && !string.IsNullOrEmpty(projectDir))
                foreach (string name in new[] { m.SourcePath, m.Path }.Where(p => !string.IsNullOrEmpty(p)).Select(p => Path.GetFileName(p)).Distinct())
                {
                    string candidate = Path.Combine(projectDir, name);
                    if (File.Exists(candidate)) { source = candidate; how = UiText.T("project.foundInFolder"); break; }
                }
            string missingName = Path.GetFileName(m.SourcePath ?? m.Path);
            if (source == null && allowPicker)
            {
                source = Dialogs.PickVideo(missingName, projectDir);
                how = UiText.T("project.linkedChosen");
            }
            if (source == null)
            {
                _status(UiText.F("project.videoMissing", missingName), true);
                return;
            }
            if (_importVideo == null) return;

            // G83: ana medya PNG dizisinden üretildiyse aynı kare hızıyla diziden yeniden hazırlanır
            string sequenceFps = m.SequenceFps != null && string.Equals(Path.GetExtension(source), ".png", StringComparison.OrdinalIgnoreCase) ? m.SequenceFps : null;
            ImportResult imported;
            if (sequenceFps == null) imported = await _importVideo(source);
            else
            {
                try { imported = await Task.Run(() => MediaImporter.ImportSequence(source, FrameRate.Parse(sequenceFps))); }
                catch (Exception ex)
                {
                    _status(UiText.F("project.sequenceRebuildFailed", ex.Message), true);
                    return;
                }
            }
            if (imported == null || _disposed) return;   // iptal ya da hata: içe aktarıcı durum çubuğuna yazdı
            CommandResult r = ClipReplacer.Relink(_session.Document, MediaArgs(imported, source, sequenceFps)).Run(_session);
            if (!r.Ok)
            {
                _status(UiText.F("project.relinkFailed", string.Join("; ", r.Errors.Select(EngineText.Message))), true);
                return;
            }
            _status(UiText.F("project.videoRelinked", how, Path.GetFileName(source)), false);
        }

        /// <summary>setMedia argümanları: çalışma kopyası + orijinal video yolu.</summary>
        public static JObject MediaArgs(ImportResult imported, string sourcePath, string sequenceFps = null)
        {
            VideoInfo info = imported.WorkingInfo;
            var args = new JObject
            {
                ["path"] = imported.WorkingCopyPath,
                ["sourcePath"] = Path.GetFullPath(sourcePath),
                ["fps"] = info.Fps.ToString(),
                ["durationMs"] = (long)Math.Round(info.Duration.TotalMilliseconds),
                ["width"] = info.DisplayWidth,
                ["height"] = info.DisplayHeight
            };
            if (sequenceFps != null) args["sequenceFps"] = sequenceFps;   // G83
            return args;
        }

        /// <summary>Hata listesini kullanıcıya: her satırda ne yanlış + nerede + ipucu.</summary>
        public static string DescribeErrors(IList<EngineError> errors)
        {
            var sb = new StringBuilder();
            foreach (EngineError e in errors.Take(8))
            {
                sb.Append("• ").Append(EngineText.Message(e));
                if (!string.IsNullOrEmpty(e.Path) && e.Path != "path") sb.Append(" [").Append(e.Path).Append(']');
                if (!string.IsNullOrEmpty(e.Hint)) sb.Append(UiText.T("project.errorHint")).Append(EngineText.Hint(e));
                sb.Append('\n');
            }
            if (errors.Count > 8) sb.Append(UiText.F("project.moreErrors", errors.Count - 8));
            sb.Append(UiText.T("project.fixInEditor"));
            return sb.ToString();
        }

        // ---------------------------------------------------------------- Dış değişiklik (FileSystemWatcher)

        private void SetFile(string path)
        {
            bool same = string.Equals(path, _filePath, StringComparison.OrdinalIgnoreCase);
            _filePath = path;
            if (!same || (path != null && _watcher == null))
            {
                StopWatcher();
                if (path != null) StartWatcher(path);
            }
            RaiseState();
        }

        private void StartWatcher(string path)
        {
            try
            {
                _watcher = new FileSystemWatcher(Path.GetDirectoryName(path), Path.GetFileName(path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime,
                    IncludeSubdirectories = false
                };
                // Olaylar HAVUZ iş parçacığında gelir: belgeye dokunmadan UI'ya taşı
                _watcher.Changed += OnWatcherEvent;
                _watcher.Created += OnWatcherEvent;
                _watcher.Renamed += OnWatcherEvent;
                _watcher.Error += (s, e) => ToUi(() => { if (_filePath != null) { StopWatcher(); StartWatcher(_filePath); } });
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                _watcher = null;
                _status(UiText.F("project.watchFailed", ex.Message), true);
            }
        }

        private void StopWatcher()
        {
            if (_watcher == null) return;
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
        }

        private void OnWatcherEvent(object sender, FileSystemEventArgs e)
        {
            // 300 ms debounce: yazıcılar dosyayı birkaç adımda yazar (.tmp → Replace); son olaydan sonra bir kez bakılır
            ToUi(() =>
            {
                if (_disposed) return;
                _debounceTimer.Stop();
                _debounceTimer.Start();
            });
        }

        private void ToUi(Action action)
        {
            try
            {
                if (!_disposed && _owner.IsHandleCreated && !_owner.IsDisposed) _owner.BeginInvoke(action);
            }
            catch (InvalidOperationException) { }   // form kapanırken tutamak gitmiş olabilir
        }

        /// <summary>
        /// Dosyayı okur (kilitliyse 3 kez 200 ms arayla), kendi yazımımızı (SHA-256) ve aynı içeriği yok sayar, geçerliyse belgeyi
        /// ReplaceDocument ile değiştirir (tek geri alma adımı). Belge kirliyse sorar. Bozuk dosyada belge değişmez, hata durum çubuğunda.
        /// </summary>
        private async Task CheckExternalChangeAsync()
        {
            if (_checking) { _checkAgain = true; return; }
            _checking = true;
            try
            {
                do
                {
                    _checkAgain = false;
                    await CheckOnceAsync();
                } while (_checkAgain && !_disposed);
            }
            finally
            {
                _checking = false;
            }
        }

        private async Task CheckOnceAsync()
        {
            string path = _filePath;
            if (path == null || _disposed) return;
            ExternalCheckCount++;

            byte[] bytes = null;
            for (int attempt = 0; attempt < LockedRetryCount && bytes == null; attempt++)
            {
                if (attempt > 0) await Task.Delay(LockedRetryDelayMs);
                if (_disposed || path != _filePath) return;
                bytes = TryReadAll(path);
            }
            if (bytes == null)
            {
                _status(File.Exists(path)
                    ? UiText.T("project.externalLocked")
                    : UiText.T("project.externalMissing"), true);
                return;
            }

            string hash = Sha256(bytes);
            if (hash == _ownWriteHash || hash == _lastExternalHash) return;   // kendi kaydımız ya da zaten incelenmiş içerik
            _lastExternalHash = hash;

            string text = Utf8NoBom.GetString(bytes);
            if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);   // BOM'lu yazan editörler
            ProjectLoadResult r = ProjectDocument.Parse(text);
            if (!r.Success)
            {
                EngineError first = r.Errors.FirstOrDefault();
                _status(UiText.F("project.externalInvalid", (first == null ? "" : EngineText.Line(first))), true);
                return;
            }

            string json = r.Document.ToJson();
            if (json == _session.Document.ToJson())
            {
                MarkSaved(json);   // içerik zaten aynı (ör. biçim farkı): yalnız "kaydedildi" say
                return;
            }
            if (_dirty && !Dialogs.AskLoadExternal(ProjectName))
            {
                _status(UiText.T("project.externalKept"), false);
                return;
            }
            if (_disposed || path != _filePath) return;

            _savedJson = json;   // Changed olayında yıldız hesaplanırken belge = dosya
            _session.ReplaceDocument(r.Document, UiText.T("project.externalChange"));
            MarkSaved(json);
            ExternalLoadCount++;
            _status(UiText.T("project.externalReloaded"), false);
            await EnsureMediaAsync(Path.GetDirectoryName(path), false);
        }

        private static byte[] TryReadAll(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var ms = new MemoryStream())
                {
                    fs.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static string HashOfFile(string path)
        {
            byte[] b = TryReadAll(path);
            return b == null ? null : Sha256(b);
        }

        private static string Sha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        // ---------------------------------------------------------------- Otomatik kayıt + kurtarma

        /// <summary>
        /// Kirli belgeyi otomatik kayıt klasörüne yazar (asıl dosyaya ASLA). Son otomatik kayıttan beri değişiklik yoksa yazmaz.
        /// Dönüş: yazıldı mı.
        /// </summary>
        public bool AutosaveNow()
        {
            if (_disposed || !_dirty) return false;
            if (CanSaveSilently) return SaveSilently();   // dosyalı proje: kurtarma kopyası değil, asıl dosyaya
            if (_session.Revision == _autosavedRevision) return false;
            string path = AutosavePath;
            try
            {
                if (_autosaveFile != null && !string.Equals(_autosaveFile, path, StringComparison.OrdinalIgnoreCase)) DeleteAutosave();
                ProjectFile.Save(path, _session.Snapshot());
                TryDelete(path + ".bak");
                _autosaveFile = path;
                _autosavedRevision = _session.Revision;
                return true;
            }
            catch (Exception ex)
            {
                // Otomatik kayıt kullanıcıyı durdurmaz: yalnız durum çubuğu
                _status(UiText.F("project.autosaveFailed", ex.Message), true);
                return false;
            }
        }

        /// <summary>Bu editörün otomatik kayıt dosyasını siler (kaydedince, temiz kapanışta, yeni/açılan projede).</summary>
        public void DeleteAutosave()
        {
            if (_autosaveFile != null)
            {
                TryDelete(_autosaveFile);
                TryDelete(_autosaveFile + ".bak");
            }
            TryDelete(AutosavePath);
            _autosaveFile = null;
            _autosavedRevision = -1;
        }

        /// <summary>Kalmış en yeni otomatik kayıt (son 7 gün, bu editörünki hariç); yoksa null.</summary>
        public RecoveryCandidate FindRecovery()
        {
            try
            {
                string dir = AutosaveDirectory;
                if (!Directory.Exists(dir)) return null;
                DateTime limit = DateTime.UtcNow.AddDays(-RecoveryDays);
                FileInfo newest = new DirectoryInfo(dir).GetFiles("*" + Extension)
                    .Where(f => f.LastWriteTimeUtc >= limit && !f.Name.Contains("_" + _autosaveId + "."))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault();
                if (newest == null) return null;
                return new RecoveryCandidate { Path = newest.FullName, Name = NameOfAutosave(newest.Name), SavedAt = newest.LastWriteTime };
            }
            catch (Exception) { return null; }   // okunamayan klasör kurtarmayı engeller, editörü değil
        }

        /// <summary>Kurtarılmış projeyi açar: kaydedilmemiş (kirli) yeni proje olarak; dosyası yoktur, ilk Kaydet yol sorar.</summary>
        public async Task<bool> RecoverAsync(RecoveryCandidate candidate)
        {
            if (candidate == null || !ConfirmDiscard()) return false;
            ProjectLoadResult r = ProjectFile.Load(candidate.Path);
            if (!r.Success)
            {
                _status(UiText.F("project.recoveryFailed", (r.Errors.Count > 0 ? EngineText.Message(r.Errors[0]) : "")), true);
                DiscardRecovery(candidate);
                return false;
            }
            DeleteAutosave();
            SetFile(null);
            _untitledName = candidate.Name;
            _savedJson = null;   // kurtarılan iş hiç kaydedilmedi: Kaydet'e kadar yıldızlı
            _session.ResetDocument(r.Document, "recover");
            UpdateDirty();
            RaiseState();
            DiscardRecovery(candidate);   // bu editör kendi otomatik kaydını yazacak
            _status(UiText.F("project.recovered", candidate.Name), false);
            await EnsureMediaAsync(null, true);
            return true;
        }

        public void DiscardRecovery(RecoveryCandidate candidate)
        {
            if (candidate == null) return;
            TryDelete(candidate.Path);
            TryDelete(candidate.Path + ".bak");
        }

        /// <summary>Kapanış: belge temizse (ya da kullanıcı kaydet/kaydetme dediyse) otomatik kayıt silinir; kirliyse kalır (kurtarma için).</summary>
        public void OnClosing(bool clean)
        {
            SaveViewState();
            if (clean || !_dirty) DeleteAutosave();
        }

        private static string NameOfAutosave(string fileName)
        {
            string name = Path.GetFileNameWithoutExtension(fileName);
            int us = name.LastIndexOf('_');
            return us > 0 && name.Length - us - 1 == 8 ? name.Substring(0, us) : name;
        }

        private static string SafeFileName(string name)
        {
            var sb = new StringBuilder(name.Length);
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in name) sb.Append(Array.IndexOf(bad, c) >= 0 ? '_' : c);
            string s = sb.ToString().Trim();
            return s.Length == 0 ? UntitledName : s;
        }

        private static void TryDelete(string path)
        {
            try { if (path != null && File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _session.Changed -= OnSessionChanged;
            StopWatcher();
            _autosaveTimer.Dispose();
            _quietTimer.Dispose();
            _debounceTimer.Dispose();
        }
    }
}
