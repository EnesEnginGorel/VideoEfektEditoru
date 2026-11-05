using System;
using System.Threading;
using MyProject.Engine.Audio;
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

        // G42: karıştırıcıdan beslenme (çok klipli proje). Dosya yerine AudioMixer'ın verdiği örnekler çalınır; çıkış ve ses saati aynıdır.
        private AudioMixer _mixer;
        private Func<ProjectDocument> _docProvider;
        private long _mixStartSample;
        private readonly float[] _mixBuf = new float[MixFrames * 2];
        private const int MixFrames = 2400;   // 50 ms: waveOut tamponuyla aynı boy
        // Çıkış kuyruğunda en çok bu kadar önceden karıştırılmış ses bekler (100 ms): ses düzeyi/solo değişikliği çalma sırasına
        // bu kadar gecikmeyle girer (waveOut'un 5×50 ms'lik tam kuyruğu ~250 ms olurdu). Kuyruk bunun altına inince hemen yenisi karıştırılır.
        private const int MixQueueAheadFrames = 4800;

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
            if (!PrepareOutput()) return false;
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

        /// <summary>Ses aygıtını (ilk kullanımda) açar ve sıfırlar. Açılamazsa false (bir kez bilgi mesajı; bu oynatıcı ömrü boyunca bir daha denenmez).</summary>
        private bool PrepareOutput()
        {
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
            return true;
        }

        /// <summary>
        /// Karıştırıcıdan beslenen çalma (G42): startMs proje zamanından başlar. Belge her blokta docProvider'dan yeniden okunur
        /// (kaydırıcı sürüklemesi birkaç yüz ms içinde duyulur; paylaşılan DEĞİŞEBİLİR durum yok, belge değişmez bir anlık görüntüdür).
        /// Ses yolu açılamazsa false: görüntü kendi saatiyle oynar.
        /// </summary>
        public bool StartMixed(IAudioSource source, Func<ProjectDocument> docProvider, long startMs)
        {
            Stop();
            if (!PrepareOutput()) return false;
            _mixer = new AudioMixer(source);
            _mixer.WarningAdded += w => { var h = Warning; if (h != null) h(w.Message); };
            _docProvider = docProvider;
            _mixStartSample = Math.Max(0, startMs) * AudioMixer.SamplesPerMs;
            _cancel = false;
            _ended = false;
            _lastProblem = null;
            _feeder = new Thread(FeedMixed) { IsBackground = true, Name = "PreviewAudioMix" };
            _feeder.Start();
            Interlocked.Increment(ref _starts);
            return true;
        }

        /// <summary>Karıştırıcının uyarısı (ör. keyframe'li hızda klip sessiz). BESLEYİCİ iş parçacığında tetiklenir.</summary>
        public event Action<string> Warning;

        /// <summary>Karıştırıcının son bloğunun ölçümleri (karıştırıcı çalmıyorsa null).</summary>
        public AudioLevels Levels { get { AudioMixer m = _mixer; return m == null ? null : m.Levels; } }

        public void Stop()
        {
            if (_feeder == null) return;
            _cancel = true;
            if (_reader != null) _reader.Cancel();          // bekleyen Read'i çözer
            if (_mixer != null) _mixer.Cancel();            // karıştırıcıdaki bekleyen ffmpeg okumalarını çözer
            if (!_feeder.Join(2000)) { /* takılan besleyici arka plan iş parçacığıdır; süreç kapanınca biter */ }
            if (_reader != null) { _reader.Dispose(); _reader = null; }
            if (_mixer != null) { _mixer.Dispose(); _mixer = null; }
            _docProvider = null;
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

        /// <summary>Karıştırıcı besleyicisi: her blokta belgenin SON anlık görüntüsünü okur, 50 ms'lik bloğu karıştırır, s16'ya çevirip çıkışa yazar.</summary>
        private void FeedMixed()
        {
            long sample = _mixStartSample;
            AudioMixer mixer = _mixer;
            long written = 0;
            try
            {
                while (!_cancel)
                {
                    // Kuyruk yeterince doluysa bekle. Çalınan örnek sayısı hiç ilerlemediyse (başlangıç dolumu ya da aygıt konum vermiyor)
                    // beklemeden yaz: Write kuyruk dolunca kendisi bekletir, kilitlenme olmaz.
                    long played = _output.PlayedFrames;
                    while (!_cancel && played > 0 && written - played > MixQueueAheadFrames)
                    {
                        Thread.Sleep(5);
                        played = _output.PlayedFrames;
                    }
                    if (_cancel) break;
                    ProjectDocument doc = _docProvider == null ? null : _docProvider();
                    if (doc == null) break;
                    long total = Timeline.ProjectDurationMs(doc) * AudioMixer.SamplesPerMs;
                    if (sample >= total) break;                       // proje bitti
                    int n = (int)Math.Min(MixFrames, total - sample);
                    mixer.RenderSamples(doc, sample, n, _mixBuf);
                    AudioMixdown.ToS16(_mixBuf, n * 2, _chunk);
                    if (!_output.Write(_chunk, n * AudioReader.BytesPerFrame, () => _cancel)) break;
                    sample += n;
                    written += n;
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
