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
using MyProject.Engine;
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
        public const string AppTitle = "Video Efekt Editörü";
        private const string UntitledName = "Adsız proje";
        private const int DefaultAutosaveIntervalMs = 60000;   // otomatik kayıt aralığı: 60 sn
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
            SetFile(null);
            _untitledName = null;
            _savedJson = empty.ToJson();
            _session.ResetDocument(empty, "new");
            MarkSaved(_savedJson);
            _status("Yeni proje.", false);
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
                string detail = ex is ProjectFileException ? ex.Message : ex.Message + " (klasöre yazma izniniz olduğundan ve dosyanın başka bir programda kilitli olmadığından emin olun)";
                _status("Proje kaydedilemedi: " + detail, true);
                Dialogs.ShowError("Proje kaydedilemedi", "Proje kaydedilemedi:\n" + detail + "\n\nÇalışmanız editörde duruyor; başka bir klasöre 'Farklı Kaydet' deneyin.");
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
            _status("Proje kaydedildi: " + full, false);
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
                _status("Proje açılamadı: " + (r.Errors.Count > 0 ? r.Errors[0].Message : "bilinmeyen hata"), true);
                Dialogs.ShowError("Proje açılamadı", "'" + Path.GetFileName(full) + "' açılamadı.\n\n" + text);
                if (r.Errors.Any(e => e.Code == ErrorCodes.NotFound)) UserSettings.RemoveRecentProject(full);
                return false;
            }

            DeleteAutosave();
            string json = r.Document.ToJson();
            SetFile(full);
            _untitledName = null;
            _lastExternalHash = HashOfFile(full);
            _savedJson = json;
            _session.ResetDocument(r.Document, "open");
            MarkSaved(json);
            UserSettings.AddRecentProject(full);
            string warn = r.Warnings.Count > 0 ? " Uyarı: " + r.Warnings[0] : "";
            _status("Proje açıldı: " + full + "." + warn, r.Warnings.Count > 0);
            await EnsureMediaAsync(Path.GetDirectoryName(full), true);
            return true;
        }

        /// <summary>Son projeler listesindeki öğe: dosyası yoksa listeden çıkarılır.</summary>
        public async Task<bool> OpenRecentAsync(string path)
        {
            if (!File.Exists(path))
            {
                UserSettings.RemoveRecentProject(path);
                _status("'" + Path.GetFileName(path) + "' bulunamadı (taşınmış ya da silinmiş olabilir); son projeler listesinden çıkarıldı.", true);
                return false;
            }
            return await OpenPathAsync(path);
        }

        /// <summary>Son projeler (en yenisi başta, en çok 8).</summary>
        public IList<string> RecentProjects { get { return UserSettings.LoadRecentProjects(); } }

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
                how = "orijinal videodan yeniden hazırlandı";
            }
            if (source == null && !string.IsNullOrEmpty(projectDir))
                foreach (string name in new[] { m.SourcePath, m.Path }.Where(p => !string.IsNullOrEmpty(p)).Select(p => Path.GetFileName(p)).Distinct())
                {
                    string candidate = Path.Combine(projectDir, name);
                    if (File.Exists(candidate)) { source = candidate; how = "proje klasöründe bulundu"; break; }
                }
            string missingName = Path.GetFileName(m.SourcePath ?? m.Path);
            if (source == null && allowPicker)
            {
                source = Dialogs.PickVideo(missingName, projectDir);
                how = "seçtiğiniz videoyla bağlandı";
            }
            if (source == null)
            {
                _status("Projenin videosu bulunamadı: " + missingName + ". Efektler duruyor; 'Video Aç…' ile videoyu yeniden bağlayabilirsiniz.", true);
                return;
            }
            if (_importVideo == null) return;

            ImportResult imported = await _importVideo(source);
            if (imported == null || _disposed) return;   // iptal ya da hata: içe aktarıcı durum çubuğuna yazdı
            CommandResult r = _session.Execute("setMedia", MediaArgs(imported, source));
            if (!r.Ok)
            {
                _status("Video bağlanamadı: " + string.Join("; ", r.Errors.Select(e => e.Message)), true);
                return;
            }
            _status("Video bulunamadı, " + how + ": " + Path.GetFileName(source) + ". Kaydedince proje yeni yolu hatırlar (Ctrl+Z geri alır).", false);
        }

        /// <summary>setMedia argümanları: çalışma kopyası + orijinal video yolu.</summary>
        public static JObject MediaArgs(ImportResult imported, string sourcePath)
        {
            VideoInfo info = imported.WorkingInfo;
            return new JObject
            {
                ["path"] = imported.WorkingCopyPath,
                ["sourcePath"] = Path.GetFullPath(sourcePath),
                ["fps"] = info.Fps.ToString(),
                ["durationMs"] = (long)Math.Round(info.Duration.TotalMilliseconds),
                ["width"] = info.DisplayWidth,
                ["height"] = info.DisplayHeight
            };
        }

        /// <summary>Hata listesini kullanıcıya: her satırda ne yanlış + nerede + ipucu.</summary>
        public static string DescribeErrors(IList<EngineError> errors)
        {
            var sb = new StringBuilder();
            foreach (EngineError e in errors.Take(8))
            {
                sb.Append("• ").Append(e.Message);
                if (!string.IsNullOrEmpty(e.Path) && e.Path != "path") sb.Append(" [").Append(e.Path).Append(']');
                if (!string.IsNullOrEmpty(e.Hint)) sb.Append("\n   İpucu: ").Append(e.Hint);
                sb.Append('\n');
            }
            if (errors.Count > 8) sb.Append("… ve ").Append(errors.Count - 8).Append(" hata daha.\n");
            sb.Append("\nDosyayı bir metin düzenleyicide düzeltip yeniden açabilirsiniz (biçim: JSON, schemaVersion 1).");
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
                _status("Proje dosyası izlenemiyor (dışarıdaki değişiklikler otomatik yüklenmeyecek): " + ex.Message, true);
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
                    ? "Proje dosyası dışarıda değişti ama okunamadı (başka bir program kilitliyor); bir sonraki değişiklikte yeniden denenecek."
                    : "Proje dosyası diskte bulunamadı (taşınmış ya da silinmiş olabilir); 'Kaydet' onu yeniden yazar.", true);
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
                _status("Proje dosyası dışarıda değişti ama geçersiz; belge DEĞİŞMEDİ. " + (first == null ? "" : first.Message + (first.Hint != null ? " (" + first.Hint + ")" : "")), true);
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
                _status("Dosyadaki değişiklik yüklenmedi; sizin sürümünüz duruyor (Kaydet dosyanın üstüne yazar).", false);
                return;
            }
            if (_disposed || path != _filePath) return;

            _savedJson = json;   // Changed olayında yıldız hesaplanırken belge = dosya
            _session.ReplaceDocument(r.Document, "dış değişiklik");
            MarkSaved(json);
            ExternalLoadCount++;
            _status("Proje dosyası dışarıda değişti, yeniden yüklendi (Ctrl+Z geri alır).", false);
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
            if (_disposed || !_dirty || _session.Revision == _autosavedRevision) return false;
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
                _status("Otomatik kayıt yazılamadı: " + ex.Message, true);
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
                _status("Kurtarılan proje okunamadı: " + (r.Errors.Count > 0 ? r.Errors[0].Message : "") + " — dosya silindi.", true);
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
            _status("Kurtarılmış proje açıldı: " + candidate.Name + ". Kaydetmeyi unutmayın (Ctrl+S).", false);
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
            _debounceTimer.Dispose();
        }
    }
}
