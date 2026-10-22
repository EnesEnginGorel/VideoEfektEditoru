using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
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

        private readonly IEffectSource _effects;
        private readonly Thread _thread;

        // Komut kuyruğu (UI -> render iş parçacığı)
        private readonly object _gate = new object();
        private readonly Queue<Action> _queue = new Queue<Action>();
        private bool _stop;

        // "Son bitmiş kare" yuvası (render -> UI)
        private readonly object _latestLock = new object();
        private byte[] _latest;
        private long _latestFrame = -1;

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

        // ---- Yalnız render iş parçacığına ait durum ----
        private Renderer _renderer;
        private bool _prepared;
        private ProjectDocument _doc;
        private bool _hasMedia;
        private string _mediaPath;
        private FrameRate _fps;
        private FrameReader _reader;
        private long _readerNext;           // okuyucunun vereceği sıradaki kare
        private byte[][] _slots;
        private long[] _slotFrame;
        private readonly Dictionary<long, int> _slotOf = new Dictionary<long, int>();
        private int _nextSlot;
        private byte[] _out;
        private long _playStartFrame;
        private long _playStartTicks;

        public PreviewPlayer(IEffectSource effects)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
            _thread = new Thread(Run) { IsBackground = true, Name = "PreviewRender" };
            _thread.Start();
        }

        public event EventHandler FrameReady;
        public event EventHandler<PreviewErrorEventArgs> Error;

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

        public void Play() { Enqueue(DoPlay); }

        public void Pause() { Enqueue(() => _playing = false); }

        /// <summary>Adım at (oynatmayı durdurur). Delta eski CurrentFrame'e değil İSTENEN kareye göre hesaplanır: art arda tuş basışları birikir.</summary>
        public void StepFrames(int delta)
        {
            Enqueue(() => _playing = false);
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
                FrameReader r = _reader;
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
                _renderer = new Renderer(_effects);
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
                        continue;
                    }

                    int waitMs = 0;
                    if (_playing) Guarded(() => waitMs = PlayTick());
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
                if (_renderer != null) { _renderer.Dispose(); _renderer = null; }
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
            _playing = false;
            CloseReader();
            _hasMedia = false;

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
            if (_playing)
            {
                // Oynatma saati yeni konumdan sürsün
                _playStartFrame = frame;
                _playStartTicks = Stopwatch.GetTimestamp();
            }
            DrawCurrent();
        }

        private void DoPlay()
        {
            if (!_hasMedia || _doc == null) return;
            long last = Interlocked.Read(ref _frameCount) - 1;
            long cur = Interlocked.Read(ref _currentFrame);
            if (cur >= last) { cur = 0; Interlocked.Exchange(ref _currentFrame, 0); SyncTargetToCurrent(); } // sondaysa baştan
            _playStartFrame = cur;
            _playStartTicks = Stopwatch.GetTimestamp();
            _playing = true;
        }

        /// <summary>Oynatma adımı: gerçek zamana göre hedef kareyi bulur. Dönüş: sonraki işe kadar beklenecek ms.</summary>
        private int PlayTick()
        {
            if (!_hasMedia || _doc == null) { _playing = false; return 0; }
            long last = Interlocked.Read(ref _frameCount) - 1;
            long cur = Interlocked.Read(ref _currentFrame);

            double elapsedSec = (Stopwatch.GetTimestamp() - _playStartTicks) / (double)Stopwatch.Frequency;
            long target = _playStartFrame + (long)Math.Floor(elapsedSec * _fps.Num / _fps.Den);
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
            return ms < 1 ? 1 : ms;
        }

        // ---------------------------------------------------------------- Çizim ve kare önbelleği

        private void DrawCurrent()
        {
            if (!_hasMedia || _doc == null) return;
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
            Interlocked.Increment(ref _framesRendered);
            var handler = FrameReady;
            if (handler != null) handler(this, EventArgs.Empty);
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
                _reader = new FrameReader(_mediaPath, _width, _height, _fps, TimeMap.MsOfFrame(_fps, frame) / 1000.0, "bt709");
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
            FrameReader r = _reader;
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
