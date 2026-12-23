using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        /// <summary>İsteğe bağlı kaynak: efekt bu videonun karesine uygulanır. null = örnek kare (SampleFrame), bugünkü davranış.</summary>
        public ThumbnailSource Source { get; set; }
        /// <summary>G59 (yalnız üretici): tohum; null = sabit küçük resim tohumu.</summary>
        public int? Seed { get; set; }
        /// <summary>G59 (yalnız üretici, durağan resim): üreticinin hangi anı (ms); null = 1000.</summary>
        public long? AtMs { get; set; }
        /// <summary>G89: doluysa kart bir KOMBO'dur (ComboContent): EffectRef/Values yok sayılır, bütün katmanları birlikte çizilir.</summary>
        public JObject Combo { get; set; }
    }

    /// <summary>
    /// Küçük resmin üzerinde çizileceği gerçek video karesi. MediaWidth/MediaHeight GÖRÜNEN boyuttur (telefon videosunda döndürme sonrası,
    /// VideoInfo.DisplayWidth/Height): kare ffmpeg'den bu boyutla beklenir.
    /// </summary>
    public sealed class ThumbnailSource
    {
        /// <summary>Çalışma kopyasının yolu (bt709 etiketli).</summary>
        public string VideoPath { get; set; }
        public FrameRate Fps { get; set; }
        /// <summary>Videonun hangi anından kare alınsın (ms).</summary>
        public long AtMs { get; set; }
        public int MediaWidth { get; set; }
        public int MediaHeight { get; set; }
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
        /// <summary>G89 (kombo döngüsü): döngünün yalnız ilk kareleri; tamamı ayrı bir sonuçla gelir. Kart beklemeden oynamaya başlar.</summary>
        public bool Partial { get; set; }
        /// <summary>null = başarılı; aksi halde Türkçe tek satır.</summary>
        public string Error { get; set; }
        /// <summary>Hata, istekteki kaynak videonun karesi okunamadığı için mi? (Çağıran örnek kareyle yeniden isteyebilir.)</summary>
        public bool SourceFailed { get; set; }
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
    public sealed partial class ThumbnailRenderer : IDisposable
    {
        /// <summary>Örnek karelerde ve her istekte efekt tohumu: aynı preset = aynı küçük resim (belirlenimli).</summary>
        private const int FixedSeed = 1234;
        private const int LoopFps = 15;
        private const int LoopMaxMs = 2000;
        private const int LoopTailMs = 300;   // döngünün sonunda efektsiz bırakılan süre: başa sararken "nefes" alır
        private const int LoopMinFrames = 6;
        private const int SourceCacheSize = 2;   // en son 2 kaynak kare saklanır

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
        private Compositor _generators;   // G59: üretici küçük resimleri (ilk istekte kurulur)
        private readonly Dictionary<long, byte[]> _samples = new Dictionary<long, byte[]>();
        private readonly Dictionary<long, byte[]> _outBuffers = new Dictionary<long, byte[]>();
        private readonly List<SourceEntry> _sourceCache = new List<SourceEntry>();
        private byte[] _readBuffer;   // kaynak okuma tamponu: yeniden kullanılır, kare başına yeni dizi yok
        private int _sourceReads;
        private long _lastSourceReadMs;

        private readonly IMediaBackend _media;

        public ThumbnailRenderer(IEffectSource effects) : this(effects, null)
        {
        }

        /// <param name="media">Kare okuyucu altyapısı; null = MediaBackends.Default (ffmpeg).</param>
        public ThumbnailRenderer(IEffectSource effects, IMediaBackend media)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
            _media = media ?? MediaBackends.Default;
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

        /// <summary>Kaynak videodan kaç kez kare OKUNDU (önbellekten verilenler sayılmaz; hatalı denemeler sayılır). Tanı/test için.</summary>
        public int SourceReadCount { get { return Volatile.Read(ref _sourceReads); } }

        /// <summary>En son kaynak okumanın süresi (ms). Tanı/test için.</summary>
        public long LastSourceReadMs { get { return Interlocked.Read(ref _lastSourceReadMs); } }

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
                if (r.Loop) _loopWanted = r.Key;   // G89: sürmekte olan başka kombonun döngüsü bırakılır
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

                    ThumbnailResult result = req.Combo != null ? RenderCombo(req) : Render(req);
                    if (result == null) continue;   // G89: yarıda bırakılan döngü (fare başka karta geçti)
                    Interlocked.Increment(ref _rendered);
                    RaiseReady(result);
                }
            }
            finally
            {
                // Renderer'ı kuran iş parçacığı bırakır (Skia nesneleri başka iş parçacığına geçmez)
                if (_renderer != null) { try { _renderer.Dispose(); } catch (Exception) { } _renderer = null; }
                if (_combos != null) { try { _combos.Dispose(); } catch (Exception) { } _combos = null; }   // G89
                if (_generators != null) { try { _generators.Dispose(); } catch (Exception) { } _generators = null; }   // G59
            }
        }

        private void RaiseReady(ThumbnailResult result)
        {
            EventHandler<ThumbnailResult> handler = Ready;
            if (handler == null) return;
            try { handler(this, result); }
            catch (Exception) { /* dinleyicinin hatası çizim iş parçacığını öldürmesin */ }
        }

        private static ThumbnailResult Fail(ThumbnailRequest req, string error, bool sourceFailed = false)
        {
            return new ThumbnailResult
            {
                Key = req.Key, Loop = req.Loop, Width = req.Width, Height = req.Height,
                Frames = new List<byte[]>(), FrameIntervalMs = 0, Error = error, SourceFailed = sourceFailed
            };
        }

        private ThumbnailResult Render(ThumbnailRequest req)
        {
            try
            {
                if (req.Width <= 0 || req.Height <= 0)
                    return Fail(req, "Küçük resim boyutu pozitif olmalı: " + req.Width + "x" + req.Height + ".");
                if (GeneratorLibrary.Resolve(_effects, req.EffectRef) != null) return RenderGenerator(req);   // G59: üretici (girdisiz, formülden)
                if (_effects.Resolve(req.EffectRef) == null)
                    return Fail(req, "bilinmeyen efekt '" + req.EffectRef + "'. "
                        + Suggest.Hint(req.EffectRef ?? string.Empty, _effects.Codes, Msg.T("engine.label.validEffects", "geçerli efektler")));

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
                byte[] sample;
                if (req.Source != null)
                {
                    string sourceError;
                    sample = SourceSampleOf(req.Source, w, h, out sourceError);
                    if (sample == null) return Fail(req, sourceError, true);
                }
                else sample = SampleOf(w, h);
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

        // ---------------------------------------------------------------- G59: üretici küçük resmi

        /// <summary>
        /// Üreticinin küçük karesi: isteğin boyutunda tuvali olan tek klipli geçici belge, editörle AYNI çizim yolundan (Compositor) geçer;
        /// "@unit px" parametreleri tuval yüksekliği/1080 ile ölçeklendiği için küçük resim büyük çıktının küçültülmüşü gibi görünür.
        /// Çok küçük boyutta ince desenler seyrelir: istenen boyuttan küçük tuval yerine çağıran gerekirse büyük isteyip küçültür.
        /// </summary>
        private ThumbnailResult RenderGenerator(ThumbnailRequest req)
        {
            int w = Math.Max(2, req.Width), h = Math.Max(2, req.Height);
            const int lengthMs = 600000;
            var doc = ProjectDocument.CreateEmpty(new FrameRate(1000, 1));   // kare dizini = ms
            doc.Canvas.Width = w;
            doc.Canvas.Height = h;
            JObject prms = req.Values != null ? req.Values["params"] as JObject : null;
            var item = new EffectItem
            {
                Id = "fx_1", Effect = req.EffectRef, Seed = req.Seed ?? FixedSeed,
                Params = prms != null ? (JObject)prms.DeepClone() : new JObject()
            };
            var track = new Track { Id = "trk_v2", Kind = ProjectDocument.VideoKind };
            track.Clips.Add(new ClipItem { Id = "cl_1", DurationMs = lengthMs, Generator = item, Transform = new TransformData(), Effects = new List<EffectItem>() });
            doc.Tracks.Add(track);
            doc.ResolveUntilEnd();   // üretici zarfını klip süresine eşitler

            if (_generators == null) _generators = new Compositor(_effects) { Media = _media };
            RenderPrepareResult prep = _generators.Prepare(doc, w, h);
            if (!prep.Ok) return Fail(req, OneLine(prep.Errors[0]));
            var frames = new List<byte[]>();
            int interval = 0;
            if (!req.Loop)
            {
                var one = new byte[w * h * 4];
                _generators.RenderFrame(one, Math.Max(0, Math.Min(lengthMs - 1, req.AtMs ?? 1000)));
                frames.Add(one);
            }
            else
            {
                int n = LoopMaxMs * LoopFps / 1000;
                for (int i = 0; i < n; i++)
                {
                    var f = new byte[w * h * 4];
                    _generators.RenderFrame(f, (long)Math.Round(i * 1000.0 / LoopFps, MidpointRounding.AwayFromZero));
                    frames.Add(f);
                }
                interval = 67;
            }
            return new ThumbnailResult { Key = req.Key, Loop = req.Loop, Width = w, Height = h, Frames = frames, FrameIntervalMs = interval, Error = null };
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

        /// <summary>Okunmuş kaynak karenin (kırpılmış, istek boyutunda) önbellek kaydı.</summary>
        private sealed class SourceEntry
        {
            public string Path;
            public long AtMs;
            public int Width, Height;
            public byte[] Pixels;
        }

        /// <summary>
        /// Kaynak videodan istek boyutunda "cover" karesi: kare, kısa kenarı hedefi kaplayacak kadar büyütülür, fazlalık ORTADAN kırpılır
        /// (16:9 karta dikey 9:16 video konunca siyah şerit yok, üst-alt kesilir).
        ///   ölçek s = max(W / mediaW, H / mediaH)  → ikisinden büyüğü: hem genişlik hem yükseklik hedefi doldurur.
        /// Kalite için kare 2 katı boyutta okunur, ortadan 2W x 2H kırpılır, 2x2 pikseller ortalanıp W x H yapılır (kutu süzgeci;
        /// ffmpeg'in bilinear küçültmesi 7-8 kat küçültmede tırtıklanırdı). Medya zaten küçükse katsayı 1 olur.
        /// Son 2 kare (yol, an, boyut) saklanır: aynı kaynaklı istekler yeniden okumaz.
        /// </summary>
        private byte[] SourceSampleOf(ThumbnailSource src, int w, int h, out string error)
        {
            error = null;
            foreach (SourceEntry c in _sourceCache)
            {
                if (c.AtMs == src.AtMs && c.Width == w && c.Height == h && string.Equals(c.Path, src.VideoPath, StringComparison.Ordinal))
                {
                    _sourceCache.Remove(c);
                    _sourceCache.Insert(0, c);   // en son kullanılan başa
                    return c.Pixels;
                }
            }

            var sw = Stopwatch.StartNew();
            try
            {
                if (string.IsNullOrWhiteSpace(src.VideoPath) || !System.IO.File.Exists(src.VideoPath))
                { error = "Küçük resim için video bulunamadı: " + src.VideoPath + "."; return null; }
                if (src.MediaWidth <= 0 || src.MediaHeight <= 0 || !src.Fps.IsValid || src.AtMs < 0)
                { error = "Küçük resim kaynağı geçersiz: " + src.MediaWidth + "x" + src.MediaHeight + ", " + src.Fps + ", an " + src.AtMs + " ms."; return null; }

                double s = Math.Max((double)w / src.MediaWidth, (double)h / src.MediaHeight);
                int coverW = Math.Max(w, (int)Math.Ceiling(src.MediaWidth * s));
                int coverH = Math.Max(h, (int)Math.Ceiling(src.MediaHeight * s));
                int k = (coverW * 2 <= src.MediaWidth && coverH * 2 <= src.MediaHeight) ? 2 : 1;
                int readW = Math.Max(w * k, (int)Math.Ceiling(src.MediaWidth * s * k));
                int readH = Math.Max(h * k, (int)Math.Ceiling(src.MediaHeight * s * k));

                int bytes = readW * readH * 4;
                if (_readBuffer == null || _readBuffer.Length < bytes) _readBuffer = new byte[bytes];
                // Çalışma kopyası her zaman "bt709" etiketlidir (MediaImporter): ffprobe'a gerek yok
                using (var reader = _media.OpenReader(src.VideoPath,readW, readH, src.Fps, src.AtMs / 1000.0, "bt709"))
                {
                    if (!reader.ReadFrame(_readBuffer))
                    {
                        // Akış bitti: çıkış kodu + stderr ile nedenini söyle (bozuk/kesik dosya mı, an sonun ötesinde mi)
                        FrameReadOutcome read = reader.Finish();
                        error = "Videodan " + src.AtMs + " ms'deki kare okunamadı. " + OneLine(read.Describe())
                            + (read.Failed || read.HasDecodeErrors ? " İpucu: " + FrameReadOutcome.Hint + "." : "");
                        return null;
                    }
                }

                // Ortadan kırp + k x k ortalama
                var pixels = new byte[w * h * 4];
                int cropX = (readW - w * k) / 2, cropY = (readH - h * k) / 2;
                int area = k * k;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int b = 0, g = 0, r = 0;
                        for (int dy = 0; dy < k; dy++)
                        {
                            int i = ((cropY + y * k + dy) * readW + cropX + x * k) * 4;
                            for (int dx = 0; dx < k; dx++, i += 4) { b += _readBuffer[i]; g += _readBuffer[i + 1]; r += _readBuffer[i + 2]; }
                        }
                        int o = (y * w + x) * 4;
                        pixels[o] = (byte)((b + area / 2) / area);
                        pixels[o + 1] = (byte)((g + area / 2) / area);
                        pixels[o + 2] = (byte)((r + area / 2) / area);
                        pixels[o + 3] = 255;
                    }
                }

                _sourceCache.Insert(0, new SourceEntry { Path = src.VideoPath, AtMs = src.AtMs, Width = w, Height = h, Pixels = pixels });
                while (_sourceCache.Count > SourceCacheSize) _sourceCache.RemoveAt(_sourceCache.Count - 1);
                return pixels;
            }
            catch (Exception ex)
            {
                error = "Küçük resim için video karesi okunamadı: " + OneLine(ex.Message);
                return null;
            }
            finally
            {
                Interlocked.Increment(ref _sourceReads);
                Interlocked.Exchange(ref _lastSourceReadMs, sw.ElapsedMilliseconds);
            }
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
