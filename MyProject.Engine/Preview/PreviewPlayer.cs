using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using MyProject.Engine.Audio;
using MyProject.Engine.Render;
using MyProject.Video;

namespace MyProject.Engine
{
    public sealed class PreviewErrorEventArgs : EventArgs
    {
        public PreviewErrorEventArgs(string message, IList<EngineError> errors)
        {
            Message = message;
            Errors = errors ?? new List<EngineError>();
        }

        /// <summary>İnsanın okuyacağı tek satırlık özet.</summary>
        public string Message { get; private set; }

        /// <summary>Efekt hazırlama hataları (boş olabilir).</summary>
        public IList<EngineError> Errors { get; private set; }
    }

    /// <summary>
    /// Editör önizlemesi. UI'yı BİLMEZ. Tek render iş parçacığı (K-025): Renderer (Skia) ve FrameReader (ffmpeg) YALNIZ o iş
    /// parçacığında yaşar. UI ile paylaşılan iki şey var: komut kuyruğu ve "son bitmiş kare" yuvası (ikisi de kilit altında).
    ///
    /// Ses (G35): oynarken ayrı bir besleyici iş parçacığı (PreviewAudio) sesi hoparlöre verir ve oynatma SAATİ ses saatidir
    /// (hoparlörden çıkan örnek / 48000); görüntü kareyi ona göre seçer. Ses yoksa/açılamazsa Stopwatch saati.
    ///
    /// Efektsiz (ham) son 60 kare bir halka havuzunda tutulur: duraklatılmışken parametre değişince kare yeniden
    /// KOD ÇÖZÜLMEDEN, önbellekteki ham kareye efektler yeniden uygulanarak çizilir. Efektli kare saklanmaz,
    /// yoksa parametre değişince eski efektli kare görünürdü.
    /// </summary>
    public sealed class PreviewPlayer : IDisposable
    {
        public const int MaxWidth = 854;
        public const int MaxHeight = 480;
        private const int CacheSize = 60;
        // Bu kadar kareden fazla ileri atlamada okuyucu yeniden başlatılır (daha azında aradaki kareler çözülüp atlanır)
        private const int MaxSkipForward = 30;
        // Ses saati bu kadar süre ilerlemezse (aygıt takıldı, ffmpeg ses vermiyor) görüntü Stopwatch saatine geçer
        private const int AudioStallMs = 750;

        /// <summary>
        /// Yeni oynatıcıların ses çıkışı. Varsayılan Windows waveOut; null = önizleme sesi yok. Sandbox'lar sahte çıkış verir
        /// (testte hoparlör çalmasın, gerçek zamanlı tüketim ölçülebilsin). Uygulama/sandbox başında bir kez atanır.
        /// </summary>
        public static Func<IAudioOutput> DefaultAudioOutput = () => new WaveOutAudioOutput();
        /// <summary>Çok klipli/ayarlı projede sesi karıştıran kaynağın üreticisi (G42). Varsayılan ffmpeg; sandbox sentetik kaynak verebilir.</summary>
        public static Func<IAudioSource> DefaultAudioSource = () => new FfmpegAudioSource();

        private readonly IEffectSource _effects;
        private readonly Thread _thread;
        private readonly RenderBackend _backend;
        private volatile GpuDevice _gpu;                       // render iş parçacığında kurulur/bırakılır
        private volatile string _cpuInfo = "CPU";

        // Komut kuyruğu (UI -> render iş parçacığı)
        private readonly object _gate = new object();
        private readonly Queue<Action> _queue = new Queue<Action>();
        private bool _stop;

        // "Son bitmiş kare" yuvası (render -> UI)
        private readonly object _latestLock = new object();
        private byte[] _latest;
        private long _latestFrame = -1;
        // G64 önce/sonra perdesi: aynı karenin EFEKTSİZ hali (yalnız perde açıkken dolar; -1 = yok/geçersiz). _latestLock altında.
        private byte[] _latestBefore;
        private long _latestBeforeFrame = -1;
        private volatile bool _beforeWanted;

        // Seek birleştirme ("son istek kazanır"): UI en son istenen kareyi buraya yazar, kuyrukta en çok BİR uygula-seek bekler.
        // Hepsi _targetLock altında: istenen kare, "bekleyen istek var mı" ve "değişti mi" bayrakları tutarlı kalsın.
        private readonly object _targetLock = new object();
        private long _targetFrame;
        private bool _seekQueued;   // kuyrukta ya da çalışıyor: yeni Seek yalnız _targetFrame'i günceller
        private bool _seekDirty;    // uygulama başladıktan sonra yeni istek geldi

        // UI'nın okuyabildiği durum
        private volatile bool _playing;
        private long _currentFrame;
        private long _frameCount;
        private volatile int _width;
        private volatile int _height;
        private int _readerRestarts, _framesDecoded, _framesRendered, _framesDropped, _documentUpdates;
        private long _lastRenderTicks;
        private int _commandsProcessed;
        private long _lastCommandTicks;
        private long _audioClockMs = -1;
        private int _playRequests, _pauseRequests;
        private volatile float _volume = 0.8f;
        private volatile bool _muted;

        // ---- Yalnız render iş parçacığına ait durum ----
        private Renderer _renderer;
        private bool _prepared;
        // G40: basit olmayan belge (çok klip, görsel, dönüşüm, kamera…) Compositor ile çizilir ("kompozisyon kipi").
        // Basit belgede eski yol (tek okuyucu + ham kare önbelleği) aynen kalır.
        private Compositor _compositor;
        private bool _compMode;
        private byte[] _compOut;
        private byte[] _compBefore;         // G64: efektsiz kare için geçici tampon (yalnız perde açıkken ayrılır)
        private bool _docHasEffects;        // G64: belgede (iz ya da klip) en az bir efekt öğesi var mı
        private bool _compErrorReported;
        private string _openPath;
        // G81: birleştirici kipine girilirken açık olan medya; dönüşte aynıysa konum korunur (kip sırasında Open gelirse null)
        private string _compEnterPath;
        private FrameRate _openFps;
        private int _openW, _openH;
        private long _openDuration;
        private bool _hasOpenArgs;
        private ProjectDocument _doc;
        private bool _hasMedia;
        private string _mediaPath;
        private FrameRate _fps;
        private IFrameSource _reader;
        private readonly IMediaBackend _media;
        private long _readerNext;           // okuyucunun vereceği sıradaki kare
        private byte[][] _slots;
        private long[] _slotFrame;
        private readonly Dictionary<long, int> _slotOf = new Dictionary<long, int>();
        private int _nextSlot;
        private byte[] _out;
        private long _playStartFrame;
        private long _playStartTicks;
        private readonly PreviewAudio _audio;
        private bool? _mediaHasAudio;       // ilk Oynat'ta bir kez ffprobe ile öğrenilir (sessiz videoda ses yolu hiç açılmaz)
        private bool _clockIsAudio;         // bu oynatmada saat sesten mi geliyor
        // G42: karıştırıcı kipi. _mixDoc besleyici iş parçacığının her blokta okuduğu SON anlık görüntüdür (değişmez nesne; yalnız referans değişir).
        private volatile ProjectDocument _mixDoc;
        private bool _audioMixedMode;       // bu oynatmanın sesi karıştırıcıdan mı geliyor
        private IAudioSource _mixSource;
        private double _lastAudioSec;
        private long _lastAudioChangeTicks;

        public PreviewPlayer(IEffectSource effects) : this(effects, DefaultAudioOutput)
        {
        }

        /// <param name="audioOutput">Ses çıkışı üreticisi; null = sessiz önizleme.</param>
        public PreviewPlayer(IEffectSource effects, Func<IAudioOutput> audioOutput) : this(effects, audioOutput, RenderBackend.Cpu)
        {
        }

        /// <summary>
        /// backend: Cpu (varsayılan; sandbox'lar ve testler), Gpu ya da Auto (arayüz). GPU bağlamı "PreviewRender" iş parçacığında kurulur
        /// ve orada kullanılır/bırakılır; GPU kurulamazsa ya da bir karede başarısız olursa o oturumun geri kalanı CPU'da sürer (çökme yok).
        /// </summary>
        public PreviewPlayer(IEffectSource effects, Func<IAudioOutput> audioOutput, RenderBackend backend)
            : this(effects, audioOutput, backend, null)
        {
        }

        /// <param name="media">Kare okuyucu altyapısı; null = MediaBackends.Default (ffmpeg).</param>
        public PreviewPlayer(IEffectSource effects, Func<IAudioOutput> audioOutput, RenderBackend backend, IMediaBackend media)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
            _media = media ?? MediaBackends.Default;
            _backend = backend;
            if (backend == RenderBackend.Cpu) _cpuInfo = "CPU";
            else _cpuInfo = "CPU (GPU bağlamı kuruluyor…)";
            _audio = new PreviewAudio(audioOutput);
            _audio.Unavailable += msg => { var h = AudioNotice; if (h != null) h(this, new PreviewErrorEventArgs(msg, null)); };
            _audio.Warning += msg => { var h = AudioNotice; if (h != null) h(this, new PreviewErrorEventArgs(msg, null)); };
            _thread = new Thread(Run) { IsBackground = true, Name = "PreviewRender" };
            _thread.Start();
        }

        public event EventHandler FrameReady;
        public event EventHandler<PreviewErrorEventArgs> Error;
        /// <summary>Ses aygıtı yok/açılamadı: bir kez, bilgi mesajı (hata değil; görüntü sessiz oynar). Render iş parçacığından gelir.</summary>
        public event EventHandler<PreviewErrorEventArgs> AudioNotice;

        /// <summary>"GPU: Intel(R) UHD Graphics" ya da "CPU" / "CPU (GPU yok: neden)" / "CPU (GPU düştü: neden)". Bağlam render iş parçacığında kurulur: ilk komut işlenene dek "kuruluyor".</summary>
        public string BackendInfo { get { GpuDevice g = _gpu; return g != null ? g.Describe() : _cpuInfo; } }

        /// <summary>Render şu an GPU'da mı (düşüş olunca false).</summary>
        public bool IsGpu { get { GpuDevice g = _gpu; return g != null && g.IsUsable; } }

        public bool IsPlaying { get { return _playing; } }
        /// <summary>Render iş parçacığı bitti mi (Dispose sonrası true). Tanı/test için.</summary>
        public bool IsStopped { get { return !_thread.IsAlive; } }
        /// <summary>Çizilen (render iş parçacığının en son işlediği) kare.</summary>
        public long CurrentFrame { get { return Interlocked.Read(ref _currentFrame); } }
        /// <summary>
        /// Kullanıcının EN SON İSTEDİĞİ kare (Seek/StepFrames anında güncellenir; oynarken CurrentFrame ile aynı).
        /// Oynatma kafası bunu gösterir: "istenen konum" ile "çizilen kare" ayrı şeylerdir, kafa fareyle aynı yerde kalmalı.
        /// </summary>
        public long TargetFrame { get { lock (_targetLock) return _targetFrame; } }
        public long FrameCount { get { return Interlocked.Read(ref _frameCount); } }
        public int Width { get { return _width; } }
        public int Height { get { return _height; } }

        // Tanı sayaçları
        public int ReaderRestarts { get { return Volatile.Read(ref _readerRestarts); } }
        public int FramesDecoded { get { return Volatile.Read(ref _framesDecoded); } }
        public int FramesRendered { get { return Volatile.Read(ref _framesRendered); } }
        public int FramesDropped { get { return Volatile.Read(ref _framesDropped); } }
        /// <summary>SetDocument kaç kez çağrıldı (efektler değişmediyse gereksiz yeniden hazırlama olmadığını test etmek için).</summary>
        public int DocumentUpdates { get { return Volatile.Read(ref _documentUpdates); } }
        public double LastRenderMs { get { return Interlocked.Read(ref _lastRenderTicks) * 1000.0 / Stopwatch.Frequency; } }

        /// <summary>Kuyrukta bekleyen komut sayısı (G35 tanı: Play kuyruğa girip işlenmiyor mu?).</summary>
        public int QueueLength { get { lock (_gate) return _queue.Count; } }
        /// <summary>Render iş parçacığının işlediği komut sayısı.</summary>
        public int CommandsProcessed { get { return Volatile.Read(ref _commandsProcessed); } }
        /// <summary>Son komut işleneli kaç ms oldu (hiç işlenmediyse -1).</summary>
        public double MsSinceLastCommand
        {
            get
            {
                long t = Interlocked.Read(ref _lastCommandTicks);
                return t == 0 ? -1 : (Stopwatch.GetTimestamp() - t) * 1000.0 / Stopwatch.Frequency;
            }
        }
        /// <summary>Play / Pause çağrı sayısı (UI'dan gelen istekler; çift tık gibi hataları yakalamak için).</summary>
        public int PlayRequests { get { return Volatile.Read(ref _playRequests); } }
        public int PauseRequests { get { return Volatile.Read(ref _pauseRequests); } }

        /// <summary>Oynarken ses saatinin videodaki konumu (ms); ses saati kullanılmıyorsa -1.</summary>
        public long AudioClockMs { get { return Interlocked.Read(ref _audioClockMs); } }
        /// <summary>Ses yolu kaç kez başlatıldı (sessiz videoda 0 kalmalı).</summary>
        public int AudioStarts { get { return _audio.Starts; } }
        /// <summary>
        /// Karıştırıcının son bloğunun tepe ölçümleri (iz başına + ana çıkış); karıştırıcı çalmıyorsa null. Başka iş parçacığından okunabilir.
        /// Ölçüm, çıkış kuyruğundaki ses kadar (~250 ms) çalmadan ÖNCEDİR.
        /// </summary>
        public AudioLevels AudioLevels { get { return _audio.Levels; } }

        // ---------------------------------------------------------------- UI'dan çağrılan (kuyruğa atan) metotlar

        public void Open(string mediaPath, FrameRate fps, int mediaWidth, int mediaHeight, long durationMs)
        {
            Enqueue(() => DoOpen(mediaPath, fps, mediaWidth, mediaHeight, durationMs));
        }

        /// <summary>Çağıran DEĞİŞMEZ kopya verir (EditorSession.Snapshot()).</summary>
        public void SetDocument(ProjectDocument snapshot)
        {
            Interlocked.Increment(ref _documentUpdates);
            Enqueue(() => DoSetDocument(snapshot));
        }

        /// <summary>
        /// Kareye git. Seek'ler BİRLEŞTİRİLİR (son istek kazanır): fare sürüklenirken saniyede 60 Seek gelir, her biri kuyrukta
        /// ayrı çalışsaydı geri sarmanın hepsi ffmpeg'i yeniden başlatırdı (60 sn'lik videoda 60 × ~85 ms ≈ 4 sn gecikme ve
        /// fare bırakıldıktan sonra kafanın kendi kendine geri kayması). Şimdi render iş parçacığı her seferinde yalnız o anki
        /// en güncel kareye gider (≤ ~12 yeniden başlatma). ThumbnailRenderer'daki "son istek kazanır" ile aynı fikir.
        /// </summary>
        public void Seek(long frameIndex)
        {
            RequestTarget(false, frameIndex);
        }

        public void Play() { Interlocked.Increment(ref _playRequests); Enqueue(DoPlay); }

        public void Pause() { Interlocked.Increment(ref _pauseRequests); Enqueue(DoPause); }

        /// <summary>Önizleme ses seviyesi (0–1) ve sessiz. Kalıcı değil; dışa aktarma sesini etkilemez.</summary>
        public void SetVolume(double volume, bool muted)
        {
            float v = (float)Math.Max(0.0, Math.Min(1.0, volume));
            _volume = v;
            _muted = muted;
            Enqueue(() => _audio.SetVolume(v, muted));
        }

        /// <summary>Son istenen ses seviyesi (0–1; varsayılan 0,8) ve sessiz durumu: aynı oynatıcıya bağlı oynatma çubukları bunu gösterir.</summary>
        public double Volume { get { return _volume; } }
        public bool Muted { get { return _muted; } }

        /// <summary>Adım at (oynatmayı durdurur). Delta eski CurrentFrame'e değil İSTENEN kareye göre hesaplanır: art arda tuş basışları birikir.</summary>
        public void StepFrames(int delta)
        {
            Enqueue(DoPause);
            RequestTarget(true, delta);
        }

        private void RequestTarget(bool relative, long value)
        {
            // Süre henüz bilinmiyorsa (Open işlenmedi) üst sınır yok: render iş parçacığı kırpar ve istenen kareyi eşitler
            long count = Interlocked.Read(ref _frameCount);
            long upper = count > 0 ? count - 1 : long.MaxValue;
            bool enqueue;
            lock (_targetLock)
            {
                long t = relative ? _targetFrame + value : value;
                if (t > upper) t = upper;
                if (t < 0) t = 0;
                _targetFrame = t;
                _seekDirty = true;
                enqueue = !_seekQueued;
                _seekQueued = true;
            }
            if (enqueue) Enqueue(ApplySeek);
        }

        /// <summary>Render iş parçacığı: en güncel istenen kareye git; çalışırken yeni istek geldiyse bir daha.</summary>
        private void ApplySeek()
        {
            long target;
            lock (_targetLock)
            {
                target = _targetFrame;
                _seekDirty = false;
            }
            try { DoSeek(target); }
            finally
            {
                bool again;
                lock (_targetLock)
                {
                    again = _seekDirty;
                    if (!again)
                    {
                        _seekQueued = false;
                        _targetFrame = Interlocked.Read(ref _currentFrame); // sınırlara kırpılmış olabilir
                    }
                }
                if (again) Enqueue(ApplySeek); // kuyruğa geri: Pause gibi komutlar araya girebilsin
            }
        }

        /// <summary>Render iş parçacığı kareyi kendisi değiştirdiyse (oynatma, açma) istenen kareyi onunla eşitler; bekleyen kullanıcı isteği varsa ona dokunmaz.</summary>
        private void SyncTargetToCurrent()
        {
            lock (_targetLock)
            {
                if (!_seekQueued) _targetFrame = Interlocked.Read(ref _currentFrame);
            }
        }

        /// <summary>Son bitmiş kareyi çağıranın tamponuna kopyalar (tampon en az Width*Height*4 bayt olmalı). Kare yoksa false.</summary>
        public bool TryCopyLatestFrame(byte[] target, out long frameIndex)
        {
            frameIndex = -1;
            if (target == null) throw new ArgumentNullException("target");
            lock (_latestLock)
            {
                if (_latestFrame < 0 || _latest == null) return false;
                if (target.Length < _latest.Length)
                    throw new ArgumentException("Tampon çok küçük: " + target.Length + " bayt, en az " + _latest.Length + " gerekir (" + _width + "x" + _height + "x4).", "target");
                Buffer.BlockCopy(_latest, 0, target, 0, _latest.Length);
                frameIndex = _latestFrame;
                return true;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _stop = true;
                Monitor.PulseAll(_gate);
            }
            if (!_thread.Join(1000))
            {
                // Okuma takılmış olabilir: ffmpeg'i öldürmek kilidi çözer
                IFrameSource r = _reader;
                if (r != null) { try { r.Dispose(); } catch (Exception) { } }
                _thread.Join(1000);
            }
        }

        private void Enqueue(Action a)
        {
            lock (_gate)
            {
                if (_stop) return;
                _queue.Enqueue(a);
                Monitor.PulseAll(_gate);
            }
        }

        // ---------------------------------------------------------------- Render iş parçacığı

        private void Run()
        {
            try
            {
                // GL bağlamı bu (render) iş parçacığına bağlıdır: burada kurulur, burada kullanılır, burada bırakılır
                string gpuReason;
                _gpu = GpuDevice.TryCreate(_backend, out gpuReason);
                _cpuInfo = _backend == RenderBackend.Cpu ? "CPU" : "CPU (" + gpuReason + ")";
                _renderer = new Renderer(_effects, _gpu);
                _compositor = new Compositor(_effects, _gpu) { Media = _media };
                while (true)
                {
                    Action cmd = null;
                    lock (_gate)
                    {
                        if (_stop) break;
                        if (_queue.Count > 0) cmd = _queue.Dequeue();
                    }

                    if (cmd != null)
                    {
                        Guarded(cmd);
                        Interlocked.Increment(ref _commandsProcessed);
                        Interlocked.Exchange(ref _lastCommandTicks, Stopwatch.GetTimestamp());
                        continue;
                    }

                    int waitMs = 0;
                    if (_playing) Guarded(() => waitMs = PlayTick());
                    // Oynatma hangi yoldan biterse bitsin (sona varma, okuma hatası, istisna) ses de durur
                    if (!_playing && _audio.IsRunning) StopAudio();
                    lock (_gate)
                    {
                        if (_stop) break;
                        if (_queue.Count > 0) continue;
                        if (!_playing) Monitor.Wait(_gate);
                        else if (waitMs > 0) Monitor.Wait(_gate, waitMs);
                    }
                }
            }
            finally
            {
                CloseReader();
                _audio.Dispose();
                if (_renderer != null) { _renderer.Dispose(); _renderer = null; }
                if (_compositor != null) { _compositor.Dispose(); _compositor = null; }
                GpuDevice g = _gpu;
                if (g != null) { g.Dispose(); _cpuInfo = "CPU (GPU bağlamı kapatıldı)"; }
            }
        }

        private void Guarded(Action a)
        {
            try { a(); }
            catch (Exception ex)
            {
                _playing = false;
                RaiseError("Önizleme hatası: " + ex.Message, null);
            }
        }

        private void DoOpen(string path, FrameRate fps, int mediaWidth, int mediaHeight, long durationMs)
        {
            _openPath = path; _openFps = fps; _openW = mediaWidth; _openH = mediaHeight; _openDuration = durationMs; _hasOpenArgs = true;
            if (_compMode) { _compEnterPath = null; return; }   // kompozisyon kipinde boyut ve süre belgeden gelir; Open yalnız (ileride dönülürse) saklanır
            _playing = false;
            StopAudio();
            CloseReader();
            _hasMedia = false;
            _mediaHasAudio = null;

            if (!fps.IsValid || mediaWidth < 1 || mediaHeight < 1)
            {
                RaiseError("Önizleme açılamadı: kare hızı ya da boyut geçersiz (" + fps + ", " + mediaWidth + "x" + mediaHeight + ").", null);
                return;
            }

            int w, h;
            FitPreview(mediaWidth, mediaHeight, out w, out h);
            int bytes = w * h * 4;

            // Havuz bir kez ayrılır; yalnız boyut değişirse yeniden (kare başına new byte[] yok)
            if (_slots == null || _out == null || _out.Length != bytes)
            {
                _slots = new byte[CacheSize][];
                for (int i = 0; i < CacheSize; i++) _slots[i] = new byte[bytes];
                _out = new byte[bytes];
            }
            _slotFrame = new long[CacheSize];
            for (int i = 0; i < CacheSize; i++) _slotFrame[i] = -1;
            _slotOf.Clear();
            _nextSlot = 0;

            lock (_latestLock)
            {
                if (_latest == null || _latest.Length != bytes) _latest = new byte[bytes];
                _latestFrame = -1;
                _latestBeforeFrame = -1;
                _width = w;
                _height = h;
            }

            _mediaPath = path;
            _fps = fps;
            Interlocked.Exchange(ref _frameCount, Math.Max(1, TimeMap.FrameAtMs(fps, durationMs)));
            Interlocked.Exchange(ref _currentFrame, 0);
            SyncTargetToCurrent();
            _hasMedia = true;

            if (_doc != null) DrawCurrent();
        }

        private static void FitPreview(int mw, int mh, out int w, out int h)
        {
            double scale = Math.Min(Math.Min((double)MaxWidth / mw, (double)MaxHeight / mh), 1.0);
            w = RoundEven(mw * scale);
            h = RoundEven(mh * scale);
            if (w > MaxWidth) w -= 2;
            if (h > MaxHeight) h -= 2;
        }

        private static int RoundEven(double v)
        {
            int e = (int)(Math.Round(v / 2.0, MidpointRounding.AwayFromZero) * 2.0);
            return e < 2 ? 2 : e;
        }

        private void DoSetDocument(ProjectDocument snapshot)
        {
            if (snapshot == null) return;
            _doc = snapshot;
            _docHasEffects = HasAnyEffect(snapshot);
            _mixDoc = snapshot;   // oynayan karıştırıcı bir sonraki bloğunda bunu okur (ses düzeyi kaydırıcısı birkaç yüz ms içinde duyulur)
            if (_playing && !_compMode && RenderService.AudioNeedsMixer(snapshot) != _audioMixedMode)
                StartClock(Interlocked.Read(ref _currentFrame));   // sessiz/solo/düzey ayarı ilk kez geldi (ya da kalktı): ses yolu değişir
            if (RenderService.UsesCompositor(snapshot)) { EnterComposition(snapshot); return; }
            if (_compMode) LeaveComposition();
            RenderPrepareResult prep = _renderer.Prepare(snapshot);
            _prepared = prep.Fps.IsValid;
            if (!prep.Ok)
                RaiseError(prep.Errors.Count + " efekt hatası: " + prep.Errors[0].Message, prep.Errors);

            if (_hasMedia && !_playing) DrawCurrent();
        }

        private void DoSeek(long frame)
        {
            if (!_hasMedia) return;
            long last = Interlocked.Read(ref _frameCount) - 1;
            if (frame > last) frame = last;
            if (frame < 0) frame = 0;
            Interlocked.Exchange(ref _currentFrame, frame);
            if (_playing) StartClock(frame);   // oynatma saati (ve ses) yeni konumdan sürsün
            DrawCurrent();
        }

        private void DoPlay()
        {
            if (!_hasMedia || _doc == null) return;
            long last = Interlocked.Read(ref _frameCount) - 1;
            long cur = Interlocked.Read(ref _currentFrame);
            if (cur >= last) { cur = 0; Interlocked.Exchange(ref _currentFrame, 0); SyncTargetToCurrent(); } // sondaysa baştan
            _playing = true;
            StartClock(cur);
        }

        private void DoPause()
        {
            _playing = false;
            StopAudio();
        }

        /// <summary>
        /// Oynatma saatini frame'den başlatır. Ses varsa ses de TAM bu karenin anından başlar ve saat ses saati olur:
        /// hoparlör ne kadar çaldıysa görüntü o kadar ilerler (ses tamponu gecikse görüntü de bekler, kayma birikmez).
        /// </summary>
        private void StartClock(long frame)
        {
            _playStartFrame = frame;
            _playStartTicks = Stopwatch.GetTimestamp();
            _clockIsAudio = false;
            Interlocked.Exchange(ref _audioClockMs, -1);
            _audioMixedMode = false;

            // G42: çok klipli / ses ayarlı projede ses karıştırıcıdan gelir (dosya tek kaynak değildir)
            ProjectDocument mixDoc = _mixDoc;
            if (mixDoc != null && RenderService.AudioNeedsMixer(mixDoc))
            {
                _audioMixedMode = true;
                if (_mixSource == null) _mixSource = DefaultAudioSource();
                if (RenderService.HasMixableAudio(mixDoc, _mixSource)
                    && _audio.StartMixed(_mixSource, () => _mixDoc, (long)Math.Round(TimeMap.MsOfFrame(_fps, frame))))
                {
                    _clockIsAudio = true;
                    _lastAudioSec = 0;
                    _lastAudioChangeTicks = Stopwatch.GetTimestamp();
                }
                return;
            }

            if (_mediaHasAudio == null) _mediaHasAudio = AudioReader.HasAudioStream(_mediaPath);
            if (_mediaHasAudio == true && _audio.Start(_mediaPath, TimeMap.MsOfFrame(_fps, frame) / 1000.0))
            {
                _clockIsAudio = true;
                _lastAudioSec = 0;
                _lastAudioChangeTicks = Stopwatch.GetTimestamp();
            }
        }

        private void StopAudio()
        {
            _audio.Stop();
            _clockIsAudio = false;
            Interlocked.Exchange(ref _audioClockMs, -1);
        }

        /// <summary>
        /// Oynatma başından bu yana geçen süre (sn). Ses saati varsa: çalınan örnek / 48000. Ses biter ya da takılırsa
        /// Stopwatch saatine KESİNTİSİZ geçilir (Stopwatch başlangıcı, o ana kadarki ses süresi kadar geriye alınır).
        /// </summary>
        private double ElapsedSeconds()
        {
            long now = Stopwatch.GetTimestamp();
            if (_clockIsAudio)
            {
                double sec;
                if (_audio.TryGetPlayedSeconds(out sec))
                {
                    if (sec != _lastAudioSec) { _lastAudioSec = sec; _lastAudioChangeTicks = now; }
                    if ((now - _lastAudioChangeTicks) * 1000.0 / Stopwatch.Frequency <= AudioStallMs)
                    {
                        Interlocked.Exchange(ref _audioClockMs, (long)Math.Round(TimeMap.MsOfFrame(_fps, _playStartFrame) + sec * 1000.0));
                        return sec;
                    }
                }
                // Ses bitti ya da takıldı: görüntü kaldığı yerden Stopwatch ile sürer
                _clockIsAudio = false;
                Interlocked.Exchange(ref _audioClockMs, -1);
                _playStartTicks = now - (long)(_lastAudioSec * Stopwatch.Frequency);
                _audio.Stop();
            }
            return (now - _playStartTicks) / (double)Stopwatch.Frequency;
        }

        /// <summary>Oynatma adımı: gerçek zamana göre hedef kareyi bulur. Dönüş: sonraki işe kadar beklenecek ms.</summary>
        private int PlayTick()
        {
            if (!_hasMedia || _doc == null) { _playing = false; return 0; }
            long last = Interlocked.Read(ref _frameCount) - 1;
            long cur = Interlocked.Read(ref _currentFrame);

            double elapsedSec = ElapsedSeconds();
            long target = _playStartFrame + (long)Math.Floor(elapsedSec * _fps.Num / _fps.Den + 1e-9);
            bool atEnd = target >= last;
            if (atEnd) target = last;

            if (target > cur)
            {
                // Araya düşen kareler çözülür ama efekt uygulanmadan atlanır (kare düşürme)
                if (target - cur > 1) Interlocked.Add(ref _framesDropped, (int)(target - cur - 1));
                Interlocked.Exchange(ref _currentFrame, target);
                SyncTargetToCurrent();
                DrawCurrent();
                if (atEnd) _playing = false;
                return 0;
            }
            if (atEnd) { _playing = false; return 0; }

            // Sıradaki karenin zamanına kadar bekle
            double nextSec = (target + 1 - _playStartFrame) * (double)_fps.Den / _fps.Num;
            int ms = (int)Math.Floor((nextSec - elapsedSec) * 1000.0);
            // Ses saati adım adım ilerleyebilir (aygıt konumu birkaç ms'de bir güncellenir): uzun uyuma, sık bak
            if (_clockIsAudio && ms > 5) ms = 5;
            return ms < 1 ? 1 : ms;
        }

        // ---------------------------------------------------------------- Çizim ve kare önbelleği

        private void DrawCurrent()
        {
            if (!_hasMedia || _doc == null) return;
            if (_compMode) { DrawComposed(); return; }
            long frame = Interlocked.Read(ref _currentFrame);
            int slot = GetRaw(frame);
            if (slot < 0) return;

            int w = _width, h = _height;
            long t0 = Stopwatch.GetTimestamp();
            if (_prepared) _renderer.RenderFrame(_slots[slot], _out, w, h, frame);
            else Buffer.BlockCopy(_slots[slot], 0, _out, 0, w * h * 4);
            Interlocked.Exchange(ref _lastRenderTicks, Stopwatch.GetTimestamp() - t0);

            lock (_latestLock)
            {
                Buffer.BlockCopy(_out, 0, _latest, 0, _latest.Length);
                _latestFrame = frame;
            }
            // G64: basit yolda efektsiz kare = ham kare (basit belgede dönüşüm yok); yalnız bellek kopyası
            if (_beforeWanted) PublishBefore(_slots[slot], frame);
            Interlocked.Increment(ref _framesRendered);
            var handler = FrameReady;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        // ---------------------------------------------------------------- Kompozisyon kipi (Compositor)

        /// <summary>
        /// Belge basit değil: tuval boyutu ve süre belgeden gelir, kareyi Compositor çizer (önizleme 480p tuval; dışa aktarma ile aynı kod).
        /// Ses karıştırıcıdan gelir (G42, StartClock); ses yoksa oynatma saati Stopwatch'tur.
        /// </summary>
        private void EnterComposition(ProjectDocument snapshot)
        {
            FrameRate fps;
            if (!FrameRate.TryParse(snapshot.Fps, out fps) || !fps.IsValid)
            {
                RaiseError("Belgedeki kare hızı anlaşılamadı: \"" + snapshot.Fps + "\".", null);
                return;
            }
            int w, h;
            FitPreview(snapshot.Canvas.Width, snapshot.Canvas.Height, out w, out h);
            RenderPrepareResult prep = _compositor.Prepare(snapshot, w, h);
            if (!prep.Fps.IsValid) { RaiseError("Önizleme hazırlanamadı: " + prep.Errors[0].Message, prep.Errors); return; }
            if (!prep.Ok) RaiseError(prep.Errors.Count + " hata: " + prep.Errors[0].Message, prep.Errors);

            if (!_compMode)
            {
                _playing = false;
                StopAudio();
                CloseReader();
                _slotOf.Clear();
                _compMode = true;
                _compEnterPath = _openPath;
            }
            _compErrorReported = false;
            _fps = fps;
            _mediaHasAudio = false;
            int bytes = w * h * 4;
            if (_compOut == null || _compOut.Length != bytes) _compOut = new byte[bytes];
            lock (_latestLock)
            {
                if (_latest == null || _latest.Length != bytes) _latest = new byte[bytes];
                _latestFrame = -1;
                _latestBeforeFrame = -1;
                _width = w;
                _height = h;
            }
            long count = Math.Max(1, TimeMap.FrameAtMs(fps, Timeline.ProjectDurationMs(snapshot)));
            Interlocked.Exchange(ref _frameCount, count);
            if (Interlocked.Read(ref _currentFrame) >= count) Interlocked.Exchange(ref _currentFrame, count - 1);
            _hasMedia = true;
            SyncTargetToCurrent();
            if (!_playing) DrawCurrent();
        }

        /// <summary>
        /// Belge yeniden basit oldu: eski yola (Open'daki medya) dön. Medya yeniden açılır ama oynatma kafası YERİNDE kalır (G81: efektin son
        /// anahtarını ya da maskesini silmek, geri almak görüntüyü 0. kareye atlatmasın). Kip sırasında başka medya açıldıysa baştan başlanır.
        /// </summary>
        private void LeaveComposition()
        {
            bool sameMedia = _compEnterPath != null && _compEnterPath == _openPath;
            double atMs = TimeMap.MsOfFrame(_fps, Interlocked.Read(ref _currentFrame));
            _compMode = false;
            _hasMedia = false;
            ProjectDocument keep = _doc;
            _doc = null;   // DoOpen eski belgeyle erken çizmesin
            if (_hasOpenArgs) DoOpen(_openPath, _openFps, _openW, _openH, _openDuration);
            _doc = keep;
            if (sameMedia && _hasMedia)
            {
                long last = Interlocked.Read(ref _frameCount) - 1;
                Interlocked.Exchange(ref _currentFrame, Math.Max(0, Math.Min(last, TimeMap.FrameAtMs(_fps, (long)Math.Round(atMs)))));
                SyncTargetToCurrent();
            }
        }

        private void DrawComposed()
        {
            long frame = Interlocked.Read(ref _currentFrame);
            long t0 = Stopwatch.GetTimestamp();
            _compositor.RenderFrame(_compOut, frame);
            Interlocked.Exchange(ref _lastRenderTicks, Stopwatch.GetTimestamp() - t0);
            Interlocked.Increment(ref _framesDecoded);

            if (_compositor.ReadErrors.Count > 0 && !_compErrorReported)
            {
                _compErrorReported = true;
                _playing = false;
                RaiseError("Kare okunamadı (kare " + frame + "): " + _compositor.ReadErrors[0].Message, _compositor.ReadErrors);
            }

            long mainTicks = Stopwatch.GetTimestamp() - t0;
            lock (_latestLock)
            {
                Buffer.BlockCopy(_compOut, 0, _latest, 0, _latest.Length);
                _latestFrame = frame;
            }
            if (_beforeWanted) RenderBeforeComposed(frame, mainTicks);
            Interlocked.Increment(ref _framesRendered);
            var handler = FrameReady;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        // ---------------------------------------------------------------- G64: önce/sonra perdesi (yalnız önizleme)

        /// <summary>
        /// Önce/sonra perdesi için efektsiz kareyi de üret (true) ya da bırak (false). Perde kapalıyken hiçbir ek iş yapılmaz:
        /// önizleme bayt bayt eskisi gibidir. Açıldığında duraklatılmışsa mevcut kare hemen yeniden çizilir.
        /// </summary>
        public void SetBeforeFrameEnabled(bool enabled)
        {
            _beforeWanted = enabled;
            if (!enabled)
            {
                lock (_latestLock) _latestBeforeFrame = -1;
                return;
            }
            Enqueue(() => { if (_hasMedia && _doc != null && !_playing) DrawCurrent(); });
        }

        public bool BeforeFrameEnabled { get { return _beforeWanted; } }

        /// <summary>
        /// Son karenin EFEKTSİZ halini çağıranın tamponuna kopyalar. Perde kapalıysa, bu kare için üretilmediyse
        /// (oynatma yavaşladı) ya da kare yoksa false. frameIndex = bu efektsiz karenin numarası (TryCopyLatestFrame'inkiyle eşleşmeli).
        /// </summary>
        public bool TryCopyLatestBeforeFrame(byte[] target, out long frameIndex)
        {
            frameIndex = -1;
            if (target == null) throw new ArgumentNullException("target");
            lock (_latestLock)
            {
                if (_latestBeforeFrame < 0 || _latestBefore == null) return false;
                if (target.Length < _latestBefore.Length)
                    throw new ArgumentException("Tampon çok küçük: " + target.Length + " bayt, en az " + _latestBefore.Length + " gerekir.", "target");
                Buffer.BlockCopy(_latestBefore, 0, target, 0, _latestBefore.Length);
                frameIndex = _latestBeforeFrame;
                return true;
            }
        }

        private void PublishBefore(byte[] source, long frame)
        {
            lock (_latestLock)
            {
                if (_latestBefore == null || _latestBefore.Length != _latest.Length) _latestBefore = new byte[_latest.Length];
                Buffer.BlockCopy(source, 0, _latestBefore, 0, _latest.Length);
                _latestBeforeFrame = frame;
            }
        }

        /// <summary>
        /// Kompozisyon kipinde efektsiz kare: aynı Compositor aynı kareyi efektler atlanarak bir kez daha çizer (kaynak kareler zaten çözülü).
        /// Oynarken iki kare çizmek kare hızını düşürürse (ilk çizim kare süresinin %40'ından uzun sürdüyse) efektsiz kare ÜRETİLMEZ
        /// (geçersiz işaretlenir; perde yalnız duraklatınca yenilenir). Belgede hiç efekt yoksa iki görüntü zaten aynıdır: kopya yeter.
        /// </summary>
        private void RenderBeforeComposed(long frame, long mainTicks)
        {
            if (_playing)
            {
                double mainMs = mainTicks * 1000.0 / Stopwatch.Frequency;
                double frameMs = 1000.0 * _fps.Den / Math.Max(1, _fps.Num);
                if (mainMs > 0.4 * frameMs)
                {
                    lock (_latestLock) _latestBeforeFrame = -1;
                    return;
                }
            }
            byte[] source = _compOut;
            if (_docHasEffects)
            {
                if (_compBefore == null || _compBefore.Length != _compOut.Length) _compBefore = new byte[_compOut.Length];
                _compositor.SkipEffects = true;
                try { _compositor.RenderFrame(_compBefore, frame); }
                finally { _compositor.SkipEffects = false; }
                source = _compBefore;
            }
            PublishBefore(source, frame);
        }

        private static bool HasAnyEffect(ProjectDocument doc)
        {
            foreach (Track t in doc.Tracks)
            {
                if (t.Items.Count > 0) return true;
                foreach (ClipItem c in t.Clips)
                    if (c.Effects != null && c.Effects.Count > 0) return true;
            }
            return false;
        }

        /// <summary>Ham (efektsiz) karenin havuz yuvasını verir; önbellekte yoksa çözer. Okunamazsa -1.</summary>
        private int GetRaw(long frame)
        {
            int slot;
            if (_slotOf.TryGetValue(frame, out slot)) return slot;

            if (_reader == null || frame < _readerNext || frame - _readerNext > MaxSkipForward)
                if (!StartReader(frame)) return -1;

            // Sıradaki kareye gelene kadar aradakileri çöz (hepsi önbelleğe girer)
            while (_readerNext <= frame)
            {
                long n = _readerNext;
                int s = SlotFor(n);
                if (!_reader.ReadFrame(_slots[s]))
                {
                    _slotFrame[s] = -1;
                    _slotOf.Remove(n);
                    HandleReadFailure(n);
                    return -1;
                }
                _readerNext = n + 1;
                Interlocked.Increment(ref _framesDecoded);
            }
            return _slotOf[frame];
        }

        private int SlotFor(long frame)
        {
            int s;
            if (_slotOf.TryGetValue(frame, out s)) return s;
            s = _nextSlot;
            _nextSlot = (_nextSlot + 1) % CacheSize;
            if (_slotFrame[s] >= 0) _slotOf.Remove(_slotFrame[s]);
            _slotFrame[s] = frame;
            _slotOf[frame] = s;
            return s;
        }

        private bool StartReader(long frame)
        {
            CloseReader();
            try
            {
                // Çalışma kopyası "bt709" etiketli: ffprobe çalıştırmadan başlar
                _reader = _media.OpenReader(_mediaPath,_width, _height, _fps, TimeMap.MsOfFrame(_fps, frame) / 1000.0, "bt709");
            }
            catch (Exception ex)
            {
                _reader = null;
                RaiseError("Video okunamadı: " + ex.Message, null);
                return false;
            }
            _readerNext = frame;
            Interlocked.Increment(ref _readerRestarts);
            return true;
        }

        private void HandleReadFailure(long frame)
        {
            string detail = _reader != null ? _reader.LastError : "";
            CloseReader();
            _playing = false;
            long count = Interlocked.Read(ref _frameCount);
            if (frame > 0 && frame >= count - 3)
            {
                // Süre bilgisi birkaç kare fazla çıkmış: gerçek sonu öğren, hata sayma
                Interlocked.Exchange(ref _frameCount, frame);
                if (Interlocked.Read(ref _currentFrame) >= frame) Interlocked.Exchange(ref _currentFrame, frame - 1);
                SyncTargetToCurrent();
                return;
            }
            RaiseError("Kare okunamadı (kare " + frame + "): " + (detail ?? "").Trim(), null);
        }

        private void CloseReader()
        {
            IFrameSource r = _reader;
            _reader = null;
            if (r != null) { try { r.Dispose(); } catch (Exception) { } }
        }

        private void RaiseError(string message, IList<EngineError> errors)
        {
            var handler = Error;
            if (handler != null) handler(this, new PreviewErrorEventArgs(message, errors));
        }
    }
}
