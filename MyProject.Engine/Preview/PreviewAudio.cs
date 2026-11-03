using System;
using System.Threading;
using MyProject.Video;

namespace MyProject.Engine
{
    /// <summary>
    /// Önizleme sesi: AudioReader (ffmpeg → PCM) ile IAudioOutput (hoparlör) arasında kendi besleyici iş parçacığı.
    /// YALNIZ PreviewPlayer'ın render iş parçacığı yönetir (Start/Stop/TryGetClock); besleyici yalnız okur ve yazar.
    /// Efekt bilmez: efektler sesi etkilemez. Duraklatma = durdurma; Oynat her seferinde o anki kareden yeniden başlatır
    /// (ses ile görüntü her oynatmada yeniden hizalanır, kayma birikmez).
    /// </summary>
    internal sealed class PreviewAudio : IDisposable
    {
        private const int ChunkBytes = 4800 * AudioReader.BytesPerFrame;   // 100 ms'lik okuma parçası (bir kez ayrılır)

        private readonly Func<IAudioOutput> _factory;
        private IAudioOutput _output;
        private bool _unavailable;           // aygıt açılamadı: bu oynatıcı ömrü boyunca bir daha denenmez (tek durum mesajı)
        private Thread _feeder;
        private AudioReader _reader;
        private volatile bool _cancel;
        private volatile bool _ended;        // okuyucu akışın sonuna geldi (kalan kuyruk çalınınca ses saati biter)
        private readonly byte[] _chunk = new byte[ChunkBytes];
        private float _volume = 0.8f;
        private bool _muted;
        private int _starts;

        public PreviewAudio(Func<IAudioOutput> factory)
        {
            _factory = factory;
        }

        /// <summary>Aygıt yoksa bir kez insanın okuyacağı mesajla tetiklenir (hata değil).</summary>
        public event Action<string> Unavailable;

        /// <summary>
        /// Ses akışı kendiliğinden bitti ama ffmpeg hata bildirdi (G39; ör. kesik dosyada ses erken biter). BESLEYİCİ iş parçacığında
        /// tetiklenir: dinleyen kendi iş parçacığına taşımalı. Görüntü etkilenmez.
        /// </summary>
        public event Action<string> Problem;

        private volatile string _lastProblem;

        /// <summary>Son çalmada okuyucunun bildirdiği sorun; yoksa null (her Start'ta sıfırlanır).</summary>
        public string LastProblem { get { return _lastProblem; } }

        public bool IsRunning { get { return _feeder != null; } }
        public int Starts { get { return Volatile.Read(ref _starts); } }

        public void SetVolume(float volume, bool muted)
        {
            _volume = volume;
            _muted = muted;
            IAudioOutput o = _output;
            if (o != null) o.Volume = muted ? 0f : volume;
        }

        /// <summary>startSeconds'tan çalmaya başlar (önceki çalma durdurulur). Ses yolu açılamazsa false: görüntü kendi saatiyle oynar.</summary>
        public bool Start(string path, double startSeconds)
        {
            Stop();
            if (_factory == null || _unavailable) return false;
            if (_output == null)
            {
                IAudioOutput o = _factory();
                if (o == null) { _unavailable = true; return false; }
                string error;
                if (!o.Open(out error))
                {
                    o.Dispose();
                    _unavailable = true;
                    var handler = Unavailable;
                    if (handler != null) handler(error ?? "Ses aygıtı açılamadı: önizleme sessiz oynatılıyor.");
                    return false;
                }
                _output = o;
            }
            _output.Volume = _muted ? 0f : _volume;
            _output.Reset();
            try { _reader = new AudioReader(path, startSeconds); }
            catch (Exception) { _reader = null; return false; }   // ses okunamadı: sessiz sür (görüntü etkilenmez)

            _cancel = false;
            _ended = false;
            _lastProblem = null;
            _feeder = new Thread(Feed) { IsBackground = true, Name = "PreviewAudio" };
            _feeder.Start();
            Interlocked.Increment(ref _starts);
            return true;
        }

        public void Stop()
        {
            if (_feeder == null) return;
            _cancel = true;
            _reader.Cancel();          // bekleyen Read'i çözer
            if (!_feeder.Join(2000)) { /* takılan besleyici arka plan iş parçacığıdır; süreç kapanınca biter */ }
            _reader.Dispose();
            _reader = null;
            _feeder = null;
            _output.Reset();           // kuyruktaki ses hemen kesilsin, sayaç 0
        }

        /// <summary>
        /// Ses saati: başlangıçtan bu yana hoparlörden çıkan örnek / 48000 (saniye). Ses çalmıyorsa ya da akış bitip kuyruk
        /// boşaldıysa false (oynatıcı kendi Stopwatch saatine geçer).
        /// </summary>
        public bool TryGetPlayedSeconds(out double seconds)
        {
            seconds = 0;
            if (_feeder == null) return false;
            if (_ended && !_output.HasQueued) return false;
            seconds = _output.PlayedFrames / (double)AudioReader.SampleRate;
            return true;
        }

        private void Feed()
        {
            int have = 0;
            try
            {
                while (!_cancel)
                {
                    int n = _reader.Read(_chunk, have, _chunk.Length - have);
                    if (n <= 0) break;
                    have += n;
                    // Yalnız tam örnek çerçevelerini yaz; yarım kalan bayt(lar) sonraki okumanın başına taşınır
                    int whole = have - have % AudioReader.BytesPerFrame;
                    if (whole == 0) continue;
                    if (!_output.Write(_chunk, whole, () => _cancel)) break;
                    if (have > whole) Buffer.BlockCopy(_chunk, whole, _chunk, 0, have - whole);
                    have -= whole;
                }

                // G39: akış kendiliğinden bittiyse ffmpeg'in nasıl bittiğine bak (kesik/bozuk dosyada ses sessizce erken biter)
                if (!_cancel)
                {
                    string problem = _reader.FinishProblem();
                    if (problem != null)
                    {
                        _lastProblem = problem;
                        var handler = Problem;
                        if (handler != null) handler(problem);
                    }
                }
            }
            catch (Exception) { /* ses hatası görüntüyü durdurmaz: saat Stopwatch'a döner */ }
            _ended = true;
        }

        public void Dispose()
        {
            Stop();
            if (_output != null) { _output.Dispose(); _output = null; }
        }
    }
}
