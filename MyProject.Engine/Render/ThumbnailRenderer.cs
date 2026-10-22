using System;
using System.Collections.Generic;
using System.Threading;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Render
{
    /// <summary>Bir küçük resim isteği: hangi efekt, hangi değerlerle, durağan mı döngü mü, ne boyutta.</summary>
    public sealed class ThumbnailRequest
    {
        /// <summary>İsteği tanıyan anahtar (çağıran koyar, örn. presetId). Aynı (Key, Loop) için bekleyen istek yenisiyle değiştirilir.</summary>
        public string Key { get; set; }
        /// <summary>"shake" ya da kullanıcı efekti için "user/&lt;code&gt;".</summary>
        public string EffectRef { get; set; }
        /// <summary>{"params":{..},"envelope":{..}} (ParamPanel.GetValues biçimi) ya da null = efektin varsayılanları.</summary>
        public JObject Values { get; set; }
        /// <summary>false: zarfın tepe anında tek kare; true: ~1 sn'lik hareketli döngü.</summary>
        public bool Loop { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }

    /// <summary>Bitmiş küçük resim. Frames BGRA bayt dizileridir (Width*Height*4); hata varsa boştur ve Error doludur.</summary>
    public sealed class ThumbnailResult : EventArgs
    {
        public string Key { get; set; }
        public bool Loop { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public IList<byte[]> Frames { get; set; }
        /// <summary>Döngüde iki kare arası süre (ms); durağanda 0.</summary>
        public int FrameIntervalMs { get; set; }
        /// <summary>null = başarılı; aksi halde Türkçe tek satır.</summary>
        public string Error { get; set; }
    }

    /// <summary>
    /// Efektlerin küçük önizlemelerini (preset kartları, düzenleme penceresi) KENDİ tek iş parçacığında çizer. UI'yı BİLMEZ.
    /// Skia nesneleri (Renderer, derlenmiş efektler) yalnız bu iş parçacığında yaşar (K-025); editörün önizleme iş parçacığıyla
    /// hiçbir şey paylaşılmaz. UI'ya bitmiş bayt dizileri verilir.
    ///
    /// "Son istek kazanır": aynı (Key, Loop) için bekleyen istek varsa yenisi onun yerine geçer; kaydırıcı sürüklenirken
    /// eski istekler boşuna çizilmez.
    ///
    /// Zaman: belge fps'i "1000/1" kurulur, yani KARE DİZİNİ = MİLİSANİYE. Zarfın tepe anını (attackMs) ve döngü karelerini
    /// tam ms'de isteyebiliriz; fps yuvarlaması karışmaz.
    /// </summary>
    public sealed class ThumbnailRenderer : IDisposable
    {
        /// <summary>Örnek karelerde ve her istekte efekt tohumu: aynı preset = aynı küçük resim (belirlenimli).</summary>
        private const int FixedSeed = 1234;
        private const int LoopFps = 15;
        private const int LoopMaxMs = 2000;
        private const int LoopTailMs = 300;   // döngünün sonunda efektsiz bırakılan süre: başa sararken "nefes" alır
        private const int LoopMinFrames = 6;

        private readonly IEffectSource _effects;
        private readonly Thread _thread;

        // Kuyruk (UI -> render iş parçacığı): anahtar sırası + anahtar → istek
        private readonly object _gate = new object();
        private readonly List<string> _order = new List<string>();
        private readonly Dictionary<string, ThumbnailRequest> _pending = new Dictionary<string, ThumbnailRequest>(StringComparer.Ordinal);
        private bool _stop;
        private int _rendered;

        // ---- Yalnız render iş parçacığına ait durum ----
        private Renderer _renderer;
        private readonly Dictionary<long, byte[]> _samples = new Dictionary<long, byte[]>();
        private readonly Dictionary<long, byte[]> _outBuffers = new Dictionary<long, byte[]>();

        public ThumbnailRenderer(IEffectSource effects)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
            _thread = new Thread(Run) { IsBackground = true, Name = "ThumbnailRender" };
            _thread.Start();
        }

        /// <summary>
        /// Bir istek bitince tetiklenir. RENDER iş parçacığında çalışır (UI iş parçacığında DEĞİL): form BeginInvoke ile alır.
        /// Dinleyicinin istisnası yutulur (iş parçacığı ölmesin).
        /// </summary>
        public event EventHandler<ThumbnailResult> Ready;

        /// <summary>Kuyrukta bekleyen (henüz çizilmeye başlamamış) istek sayısı.</summary>
        public int PendingCount { get { lock (_gate) return _pending.Count; } }

        /// <summary>Şimdiye kadar çizilen (Ready tetiklenen) istek sayısı.</summary>
        public int RenderedCount { get { return Volatile.Read(ref _rendered); } }

        /// <summary>Render iş parçacığı bitti mi (Dispose sonrası true). Tanı/test için.</summary>
        public bool IsStopped { get { return !_thread.IsAlive; } }

        public void Request(ThumbnailRequest r)
        {
            if (r == null) throw new ArgumentNullException("r");
            string key = (r.Key ?? string.Empty) + "|" + (r.Loop ? "L" : "S");
            lock (_gate)
            {
                if (_stop) return;
                if (!_pending.ContainsKey(key)) _order.Add(key);
                _pending[key] = r;   // varsa yerine geçer: son kazanır
                Monitor.PulseAll(_gate);
            }
        }

        public void CancelPending()
        {
            lock (_gate)
            {
                _order.Clear();
                _pending.Clear();
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _stop = true;
                _order.Clear();
                _pending.Clear();
                Monitor.PulseAll(_gate);
            }
            if (Thread.CurrentThread != _thread) _thread.Join(1000);
        }

        // ---------------------------------------------------------------- Render iş parçacığı

        private void Run()
        {
            try
            {
                _renderer = new Renderer(_effects);
                while (true)
                {
                    ThumbnailRequest req;
                    lock (_gate)
                    {
                        while (!_stop && _order.Count == 0) Monitor.Wait(_gate);
                        if (_stop) break;
                        string key = _order[0];
                        _order.RemoveAt(0);
                        req = _pending[key];
                        _pending.Remove(key);
                    }

                    ThumbnailResult result = Render(req);
                    Interlocked.Increment(ref _rendered);
                    RaiseReady(result);
                }
            }
            finally
            {
                // Renderer'ı kuran iş parçacığı bırakır (Skia nesneleri başka iş parçacığına geçmez)
                if (_renderer != null) { try { _renderer.Dispose(); } catch (Exception) { } _renderer = null; }
            }
        }

        private void RaiseReady(ThumbnailResult result)
        {
            EventHandler<ThumbnailResult> handler = Ready;
            if (handler == null) return;
            try { handler(this, result); }
            catch (Exception) { /* dinleyicinin hatası çizim iş parçacığını öldürmesin */ }
        }

        private static ThumbnailResult Fail(ThumbnailRequest req, string error)
        {
            return new ThumbnailResult
            {
                Key = req.Key, Loop = req.Loop, Width = req.Width, Height = req.Height,
                Frames = new List<byte[]>(), FrameIntervalMs = 0, Error = error
            };
        }

        private ThumbnailResult Render(ThumbnailRequest req)
        {
            try
            {
                if (req.Width <= 0 || req.Height <= 0)
                    return Fail(req, "Küçük resim boyutu pozitif olmalı: " + req.Width + "x" + req.Height + ".");
                if (_effects.Resolve(req.EffectRef) == null)
                    return Fail(req, "bilinmeyen efekt '" + req.EffectRef + "'. "
                        + Suggest.Hint(req.EffectRef ?? string.Empty, _effects.Codes, "geçerli efektler"));

                // Boş belge: fps 1000/1 → kare dizini = ms. Efekt addEffect ile gelir (parametre/zarf doğrulamasını komut yapar).
                var session = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(1000, 1)), _effects, null, FixedSeed);
                var args = new JObject
                {
                    ["effect"] = req.EffectRef,
                    ["startMs"] = 0,
                    ["seed"] = FixedSeed
                };
                JObject prms = req.Values != null ? req.Values["params"] as JObject : null;
                JObject env = req.Values != null ? req.Values["envelope"] as JObject : null;
                if (prms != null) args["params"] = prms.DeepClone();
                if (env != null && env.HasValues) args["envelope"] = env.DeepClone();

                CommandResult added = session.Execute("addEffect", args);
                if (!added.Ok) return Fail(req, OneLine(added.Errors[0]));

                EnvelopeData e = session.Document.EffectsTrack.Items[0].Envelope;
                RenderPrepareResult prep = _renderer.Prepare(session.Snapshot());
                if (!prep.Ok) return Fail(req, OneLine(prep.Errors[0]));

                int w = req.Width, h = req.Height;
                byte[] sample = SampleOf(w, h);
                byte[] scratch = OutBufferOf(w, h);
                var frames = new List<byte[]>();
                int interval = 0;

                if (!req.Loop)
                {
                    // Durağan: zarfın tepe anı (attackMs'te zarf = 1, efekt en güçlü)
                    frames.Add(RenderAt(sample, scratch, w, h, e.AttackMs));
                }
                else
                {
                    long length = Math.Min(e.TotalMs + LoopTailMs, LoopMaxMs);
                    int n = Math.Max(LoopMinFrames, (int)Math.Round(length * LoopFps / 1000.0, MidpointRounding.AwayFromZero));
                    for (int i = 0; i < n; i++)
                    {
                        long ms = (long)Math.Round(i * 1000.0 / LoopFps, MidpointRounding.AwayFromZero);
                        frames.Add(RenderAt(sample, scratch, w, h, ms));
                    }
                    interval = 67;   // 1000/15 ≈ 66,7 ms
                }

                return new ThumbnailResult
                {
                    Key = req.Key, Loop = req.Loop, Width = w, Height = h,
                    Frames = frames, FrameIntervalMs = interval, Error = null
                };
            }
            catch (Exception ex)
            {
                // Hiçbir istisna iş parçacığını öldürmesin; kart hata metni gösterir
                return Fail(req, "Küçük resim çizilemedi: " + OneLine(ex.Message));
            }
        }

        /// <summary>Kareyi çizer ve sonuç için YENİ bir diziye kopyalar (iç tampon yeniden kullanılır, kopya istek başına bir kez ayrılır).</summary>
        private byte[] RenderAt(byte[] sample, byte[] scratch, int w, int h, long ms)
        {
            _renderer.RenderFrame(sample, scratch, w, h, ms);   // fps 1000/1: kare dizini = ms
            var copy = new byte[w * h * 4];
            Buffer.BlockCopy(scratch, 0, copy, 0, copy.Length);
            return copy;
        }

        private byte[] SampleOf(int w, int h)
        {
            long key = ((long)w << 32) | (uint)h;
            byte[] s;
            if (!_samples.TryGetValue(key, out s))
            {
                s = new byte[w * h * 4];
                SampleFrame.Fill(s, w, h);
                _samples[key] = s;
            }
            return s;
        }

        private byte[] OutBufferOf(int w, int h)
        {
            long key = ((long)w << 32) | (uint)h;
            byte[] b;
            if (!_outBuffers.TryGetValue(key, out b)) { b = new byte[w * h * 4]; _outBuffers[key] = b; }
            return b;
        }

        private static string OneLine(EngineError err)
        {
            string text = err.Message;
            if (!string.IsNullOrEmpty(err.Hint)) text += " " + err.Hint;
            return OneLine(text);
        }

        private static string OneLine(string text)
        {
            return (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        }
    }
}
