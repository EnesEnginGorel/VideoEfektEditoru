using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace MyProject.Effects
{
    /// <summary>
    /// Sıralı efekt zinciri: kare → efekt1 → ara yüzey → efekt2 → … → hedef.
    /// Sıra önemlidir (önce bükme sonra renk ≠ önce renk sonra bükme).
    /// Ara sonuçlar iki yüzey arasında gidip gelir ("ping-pong"): bir efekt A'dan okuyup B'ye yazar, sonraki B'den okuyup A'ya.
    /// Aynı yüzeyden okuyup aynı yüzeye yazmak yarım güncellenmiş piksellere yol açardı.
    ///
    /// CPU ve GPU AYNI koddur: yüzeyler RenderTarget'tır (CPU bitmap'i ya da GPU yüzeyi); uniform atama, karışım kararları ve
    /// LinearBlend tek yerde (ApplyOne) durur, yalnız "hedefe nasıl çizilir" RenderTarget'ın içindedir.
    /// </summary>
    public sealed class EffectChain : IDisposable
    {
        public List<EffectInstance> Items { get; } = new List<EffectInstance>();
        /// <summary>Kare hızı; yalnız uFrame = floor(zaman * Fps + 0.5) için kullanılır.</summary>
        public double Fps { get; set; } = 30;

        private RenderTarget _pingA;
        private RenderTarget _pingB;
        private SKBitmap _byteIn;
        private SKBitmap _byteOut;
        private RenderTarget _gpuIn;    // GPU bayt yolu: kare buraya yüklenir
        private RenderTarget _gpuOut;   // ... ve sonuç buradan indirilir
        private LinearBlend _linear;
        // GPU'da bir shader/blender ilk kullanımda sınanır (derlenmediyse Skia çizimi SESSİZCE atlar → sessiz bozuk kare olmasın)
        private readonly HashSet<CompiledEffect> _gpuVerified = new HashSet<CompiledEffect>();
        private readonly HashSet<string> _gpuBlendersVerified = new HashSet<string>();
        // G58 çok geçişli efekt: ara dokular (1/2, 1/4, 1/8 çözünürlük) zincirde bir HAVUZDA durur; kare başına yeniden ayrılmaz
        private sealed class PassTex { public RenderTarget Target; public bool Used; public bool Claimed; }   // Claimed: bu efekt koşusunda en az bir geçiş kullandı
        private readonly List<PassTex> _passPool = new List<PassTex>();
        private int _poolW, _poolH;
        private readonly HashSet<KeyValuePair<CompiledEffect, int>> _gpuPassVerified = new HashSet<KeyValuePair<CompiledEffect, int>>();
        /// <summary>Tanı/test: şimdiye kadar çalıştırılan ARA geçiş sayısı (son geçiş hariç). Efekt etkisizken artmamalı.</summary>
        public long IntermediatePassesRun { get; private set; }
        /// <summary>Tanı/test: havuzdaki ara dokuların toplam bellek boyutu (bayt).</summary>
        public long PassTextureBytes { get { long b = 0; foreach (PassTex t in _passPool) b += (long)t.Target.Width * t.Target.Height * 4; return b; } }
        private static readonly SKColor Sentinel = new SKColor(255, 0, 255, 255);

        /// <summary>
        /// true (varsayılan): add/screen ışık efektleri lineer ışık uzayında karışır (G40). false = eski davranış (gamma kodlu sayılar
        /// doğrudan toplanır); yalnız karşılaştırma ve "bilerek-boz" testi için.
        /// </summary>
        public static bool LinearLightBlend = true;

        /// <summary>
        /// null (varsayılan): bayt yolu (Render(byte[], byte[]…)) CPU'da çizer. Verilirse GPU'da çizer; hata olursa GpuException fırlar,
        /// çağıran UseGpu(null) ile CPU'ya döner.
        /// </summary>
        public IGpuTargets Gpu { get; private set; }

        /// <summary>GPU kaynağını değiştirir (null = CPU). GPU'ya ait yüzeyler bırakılır; CPU yüzeylerine dokunulmaz.</summary>
        public void UseGpu(IGpuTargets gpu)
        {
            ReleaseGpuSurfaces();
            Gpu = gpu;
        }

        /// <summary>GPU'ya ait ara yüzeyleri bırakır (CPU'ya düşmeden önce çağrılır).</summary>
        public void ReleaseGpuSurfaces()
        {
            if (_pingA != null && _pingA.IsGpu) { _pingA.Dispose(); _pingA = null; }
            if (_pingB != null && _pingB.IsGpu) { _pingB.Dispose(); _pingB = null; }
            if (_gpuIn != null) { _gpuIn.Dispose(); _gpuIn = null; }
            if (_gpuOut != null) { _gpuOut.Dispose(); _gpuOut = null; }
            for (int i = _passPool.Count - 1; i >= 0; i--)
                if (_passPool[i].Target.IsGpu) { _passPool[i].Target.Dispose(); _passPool.RemoveAt(i); }
            _gpuVerified.Clear();
            _gpuPassVerified.Clear();
            _gpuBlendersVerified.Clear();
        }

        /// <summary>Ham BGRA8888 (Premul, kareler opak) bayt dizisiyle çalışan sürüm. Diziler en az w*h*4 bayt olmalı.</summary>
        public void Render(byte[] bgraIn, byte[] bgraOut, int width, int height, double timeSeconds)
        {
            if (bgraIn == null) throw new ArgumentNullException("bgraIn");
            if (bgraOut == null) throw new ArgumentNullException("bgraOut");
            if (width <= 0 || height <= 0) throw new ArgumentException("Kare boyutu pozitif olmalı: " + width + "x" + height);
            long need = (long)width * height * 4;
            if (bgraIn.Length < need) throw new ArgumentException("bgraIn çok kısa: " + width + "x" + height + " için en az " + need + " bayt gerekir, verilen " + bgraIn.Length + ".");
            if (bgraOut.Length < need) throw new ArgumentException("bgraOut çok kısa: " + width + "x" + height + " için en az " + need + " bayt gerekir, verilen " + bgraOut.Length + ".");
            if (ReferenceEquals(bgraIn, bgraOut)) throw new ArgumentException("bgraIn ve bgraOut aynı dizi olamaz.");

            if (Gpu != null)
            {
                // GPU: kare bir kez yüklenir, bütün zincir GPU'da döner, sonuç bir kez indirilir
                if (!Gpu.IsUsable) throw new GpuException("GPU artık kullanılamıyor (bağlam kapatıldı ya da hata sonrası bırakıldı).");
                EnsureGpu(ref _gpuIn, width, height);
                EnsureGpu(ref _gpuOut, width, height);
                _gpuIn.WriteBytes(bgraIn);
                Render(_gpuIn, _gpuOut, timeSeconds);
                _gpuOut.ReadBytes(bgraOut);
                return;
            }

            Ensure(ref _byteIn, width, height);
            Ensure(ref _byteOut, width, height);
            CopyToBitmap(bgraIn, _byteIn);
            Render(_byteIn, _byteOut, timeSeconds);
            CopyFromBitmap(_byteOut, bgraOut);
        }

        private void EnsureGpu(ref RenderTarget t, int w, int h)
        {
            if (t != null && t.Width == w && t.Height == h) return;
            if (t != null) t.Dispose();
            t = Gpu.CreateTarget(w, h);
        }

        public void Render(SKBitmap source, SKBitmap destination, double timeSeconds)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (destination == null) throw new ArgumentNullException("destination");
            if (ReferenceEquals(source, destination)) throw new ArgumentException("source ve destination aynı bitmap olamaz.");
            if (source.Width != destination.Width || source.Height != destination.Height)
                throw new ArgumentException("source (" + source.Width + "x" + source.Height + ") ve destination (" + destination.Width + "x" + destination.Height + ") aynı boyutta olmalı.");
            using (RenderTarget s = RenderTarget.Wrap(source))
            using (RenderTarget d = RenderTarget.Wrap(destination))
                Render(s, d, timeSeconds);
        }

        /// <summary>Hedef türüne göre (CPU bitmap / GPU yüzeyi) çizer; efekt ve karışım mantığı iki türde de AYNI koddur.</summary>
        public void Render(RenderTarget source, RenderTarget destination, double timeSeconds)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (destination == null) throw new ArgumentNullException("destination");
            if (ReferenceEquals(source, destination)) throw new ArgumentException("source ve destination aynı hedef olamaz.");
            if (source.Width != destination.Width || source.Height != destination.Height)
                throw new ArgumentException("source (" + source.Width + "x" + source.Height + ") ve destination (" + destination.Width + "x" + destination.Height + ") aynı boyutta olmalı.");

            var active = new List<EffectInstance>(Items.Count);
            foreach (var it in Items)
                if (it.Mix > 0f && it.IsActiveAt(timeSeconds)) active.Add(it);

            if (active.Count == 0)
            {
                Copy(source, destination);
                return;
            }

            int w = source.Width, h = source.Height;
            if (active.Count >= 2) EnsurePing(ref _pingA, destination, w, h);
            if (active.Count >= 3) EnsurePing(ref _pingB, destination, w, h);

            RenderTarget current = source;
            for (int k = 0; k < active.Count; k++)
            {
                bool last = k == active.Count - 1;
                RenderTarget target = last ? destination : (k % 2 == 0 ? _pingA : _pingB);
                ApplyOne(active[k], current, target, timeSeconds);
                current = target;
            }
        }

        private static void EnsurePing(ref RenderTarget ping, RenderTarget like, int w, int h)
        {
            if (ping != null && ping.Width == w && ping.Height == h && ping.IsGpu == like.IsGpu) return;
            if (ping != null) ping.Dispose();
            ping = like.CreateSibling(w, h);
        }

        private void ApplyOne(EffectInstance inst, RenderTarget input, RenderTarget output, double timeSeconds)
        {
            int w = input.Width, h = input.Height;
            CompiledEffect fx = inst.Effect;
            double localSec = timeSeconds - inst.StartSeconds;
            double durSec = inst.Values.Envelope.TotalMs / 1000.0;
            float scale = h / 1080f;   // @unit px parametreleri 1080p pikselidir

            // G58: çok geçişli efekt etkisizken (zarf 0) ara geçişlerin HİÇBİRİ çalışmaz: kare aynen geçer (hız; "uEnv = 0 → kare değişmez" sözleşmesi)
            if (fx.IsMultiPass && inst.Values.Envelope.Evaluate(localSec * 1000.0) <= 0.0)
            {
                Copy(input, output);
                return;
            }

            // Standart uniform'lar (yalnız shader'ın bildirdikleri atanır)
            fx.SetFloats("uResolution", new float[] { w, h });
            fx.SetFloat("uTime", (float)localSec);
            fx.SetFloat("uDuration", (float)durSec);
            fx.SetFloat("uProgress", durSec > 0 ? (float)(localSec / durSec) : 0f);
            fx.SetFloat("uEnv", (float)inst.Values.Envelope.Evaluate(localSec * 1000.0));
            fx.SetFloat("uIntensity", inst.Intensity);
            fx.SetFloat("uSeed", inst.Seed);
            fx.SetFloat("uFrame", (float)Math.Floor(timeSeconds * Fps + 0.5));
            fx.SetFloat("uScale", scale);

            // Kullanıcı parametreleri
            foreach (var p in inst.Descriptor.Params)
            {
                if (p.Type == "color")
                {
                    string hex;
                    if (!inst.Values.Colors.TryGetValue(p.Name, out hex)) hex = p.DefaultColor;
                    fx.SetFloats(p.Name, TextHelp.HexToRgb01(hex));
                }
                else
                {
                    float v;
                    if (!inst.Values.Floats.TryGetValue(p.Name, out v)) v = (float)p.Default;
                    v = (float)p.Quantize(v);          // G57-A: @int/@choice → aşağı yuvarla (keyframe ara değeri 2,7 → 2)
                    if (p.Unit == "px") v *= scale;   // 12 px (1080p) → 480p'de 5,33 px: görüntüye oranı aynı kalır
                    fx.SetFloat(p.Name, v);
                }
            }

            var passSnaps = new List<SKImage>();   // ara dokuların görüntüleri: çizim bitince bırakılır
            try
            {
            using (SKImage image = input.Snapshot())
            {
                if (fx.IsMultiPass) RunIntermediatePasses(fx, image, output, w, h, passSnaps);
                else fx.SetImage(image);
                if (output.IsGpu && _gpuVerified.Add(fx)) ProbeShader(fx, output);
                using (SKShader shader = fx.Build())
                using (var scope = output.Draw())
                using (var paint = new SKPaint())
                {
                    SKCanvas canvas = scope.Canvas;
                    paint.Shader = shader;
                    var rect = new SKRect(0, 0, w, h);
                    string blend = inst.BlendOverride ?? (inst.Descriptor != null ? inst.Descriptor.Meta.Blend : "normal");   // G57-B: kullanıcı seçimi önce
                    if ((blend == "add" || blend == "screen") && LinearLightBlend)
                    {
                        // Işık efekti (add/screen): kare olduğu gibi konur, ışık üstüne LİNEER uzayda karışır (LinearBlend: ışığı lineere aç, topla/screen, geri kodla).
                        // Gamma kodlu sayıları doğrudan toplamak orta tonları patlatır; yumuşak parıltı için lineer.
                        using (var copy = new SKPaint { BlendMode = SKBlendMode.Src }) canvas.DrawImage(image, 0, 0, copy);   // Src: düz kopya (SrcOver karışım hesabı yok, ~1 ms kazanç)
                        if (_linear == null) _linear = new LinearBlend();
                        if (output.IsGpu && _gpuBlendersVerified.Add(blend + (inst.Mix >= 1f ? "1" : "m"))) ProbeBlender(blend == "screen", inst.Mix, output);
                        using (SKBlender blender = _linear.Build(blend == "screen", inst.Mix))
                        {
                            paint.Blender = blender;
                            canvas.DrawRect(rect, paint);
                        }
                    }
                    else if (blend != null && blend != "normal")
                    {
                        // Overlay efekti: shader SİYAH zeminde ışık (ya da renk) üretir; motor onu girdinin ÜSTÜNE karışım moduyla bindirir.
                        // Kareler opak → Premul = düz renk, aşağıdaki formüller doğrudan 0–1 renk değerleri üzerinde geçerli (k = kare, ı = ışık):
                        //   add      (Plus)    : k + ı             → parlaklık toplanır, beyaza doyar: "patlama" hissi (flaş halkası, kıvılcım)
                        //   screen   (Screen)  : 1 − (1−k)(1−ı)    → asla 1'i aşmaz, yumuşak aydınlatır (ışık sızıntısı)
                        //   multiply (Multiply): k · ı             → yalnız karartır (gölge, renk filtresi); beyaz = etkisiz
                        // Siyah ışık (ı = 0) add/screen'de kareyi değiştirmez: uEnv = 0 → kare aynen kalır.
                        // Mix, boyanın alfası olur: ı yerine Mix·ı bindirilir (add: k + Mix·ı; screen/multiply: kare ile sonucun Mix karışımı).
                        canvas.DrawImage(image, 0, 0);
                        paint.BlendMode = BlendModeMap.Skia(blend);
                        paint.Color = new SKColor(255, 255, 255, (byte)Math.Round(Math.Min(1f, Math.Max(0f, inst.Mix)) * 255f));
                        canvas.DrawRect(rect, paint);
                    }
                    else if (inst.Mix >= 1f)
                    {
                        paint.BlendMode = SKBlendMode.Src;
                        canvas.DrawRect(rect, paint);
                    }
                    else
                    {
                        // Önce girdiyi koy, üstüne efekt çıktısını Mix opaklığıyla bindir
                        canvas.DrawImage(image, 0, 0);
                        paint.BlendMode = SKBlendMode.SrcOver;
                        paint.Color = new SKColor(255, 255, 255, (byte)Math.Round(Math.Max(0f, inst.Mix) * 255f));
                        canvas.DrawRect(rect, paint);
                    }
                }
            }
            }
            finally
            {
                foreach (SKImage s in passSnaps) s.Dispose();
            }
        }

        /// <summary>
        /// Çok geçişli efekt: SON geçişten önceki her geçişi kendi (küçük) dokusuna çizer ve SON geçişin çocuklarını bağlar;
        /// son geçişi çağıran (ApplyOne) hedefe çizer. Her geçişin main(p)'si KENDİ çıktı dokusunun pikselindedir; okuduğu her doku
        /// (image dahil) motorca p'ye göre ölçeklenerek bağlanır, yani yazar hep kendi p'siyle okur.
        /// </summary>
        private void RunIntermediatePasses(CompiledEffect fx, SKImage image, RenderTarget like, int w, int h, List<SKImage> snaps)
        {
            if (_poolW != w || _poolH != h)
            {
                // kare boyutu değişti: eski boyuttaki ara dokular artık işe yaramaz
                foreach (PassTex t in _passPool) t.Target.Dispose();
                _passPool.Clear();
                _poolW = w; _poolH = h;
            }
            foreach (PassTex t in _passPool) { t.Used = false; t.Claimed = false; }

            int n = fx.PassCount;
            var outputs = new Dictionary<string, SKImage>();   // geçiş adı → çıktısı
            var sizes = new Dictionary<string, int[]>();
            // Ara doku ömrü: bir çıktı, onu okuyan SON geçişten sonra ölür ve dokusu (aynı ya da daha küçük boyutlu bir sonraki geçişe) yeniden kullanılır.
            // Böylece glow gibi 6 ara çıktılı bir efekt 6 değil ~3 yüzey tutar (bellek).
            var lastRead = new Dictionary<string, int>();
            for (int kk = 0; kk < n; kk++)
                foreach (string nm in fx.PassSpec(kk).Inputs) lastRead[nm] = kk;
            var owner = new Dictionary<string, PassTex>();
            for (int k = 0; k < n; k++)
            {
                EffectPassSpec spec = fx.PassSpec(k);
                bool last = k == n - 1;
                int pw = last ? w : spec.WidthFor(w), ph = last ? h : spec.HeightFor(h);
                fx.SetPassFloats(k, "uResolution", new float[] { pw, ph });
                fx.SetPassFloat(k, "uPassScale", last ? 1f : spec.Scale);
                fx.BindPassChild(k, "image", image, w, h, pw, ph);
                foreach (string nm in spec.Inputs)
                    fx.BindPassChild(k, nm, outputs[nm], sizes[nm][0], sizes[nm][1], pw, ph);
                if (last) return;

                PassTex tex = AcquirePassTex(like, pw, ph);
                using (SKShader shader = fx.BuildPass(k))
                {
                    if (like.IsGpu && _gpuPassVerified.Add(new KeyValuePair<CompiledEffect, int>(fx, k))) ProbeShaderObject(shader, like, "'" + spec.Name + "' geçişi");
                    using (var scope = tex.Target.Draw())
                    using (var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src })
                        scope.Canvas.DrawRect(0, 0, pw, ph, paint);
                }
                SKImage snap = tex.Target.Snapshot();
                if (tex.Target.Width != pw || tex.Target.Height != ph)
                {
                    // daha büyük, ölü bir dokuyu yeniden kullandık: yalnız sol-üst pw×ph bölgesi bu geçişin çıktısıdır
                    SKImage sub = snap.Subset(new SKRectI(0, 0, pw, ph));
                    snap.Dispose();
                    if (sub == null) throw new InvalidOperationException("Ara dokunun alt bölgesi alınamadı (" + pw + "x" + ph + ").");
                    snap = sub;
                }
                snaps.Add(snap);
                outputs[spec.Name] = snap;
                sizes[spec.Name] = new[] { pw, ph };
                owner[spec.Name] = tex;
                IntermediatePassesRun++;
                // bu geçişin okuduğu ve artık kimsenin okumayacağı çıktıların dokularını serbest bırak (bu çıktının kendisi hiç okunmuyorsa onunki de)
                foreach (string nm in spec.Inputs)
                    if (lastRead[nm] == k) owner[nm].Used = false;
                if (!lastRead.ContainsKey(spec.Name)) tex.Used = false;
            }
        }

        private PassTex AcquirePassTex(RenderTarget like, int pw, int ph)
        {
            // Her kare İLK karenin yerleşimini tekrarlamalı (bellek ilk karede oturur, sonra değişmez):
            //  1) bu koşuda daha önce kullanılıp ölmüş dokulardan sığanların EN BÜYÜĞÜ,
            //  2) yoksa önceki kareden kalan, henüz dokunulmamış TAM boyutlu doku (ilk karede tam bu anda ayrılan).
            // Yalnız "en büyük ölü doku" seçilseydi, küçük bir İLK geçiş (glow 'area', 1/8) ikinci karede yarım boyutlu dokuyu kapar,
            // ardından gelen yarım boyutlu geçiş yenisini ayırırdı.
            PassTex best = null;
            foreach (PassTex t in _passPool)
            {
                if (t.Used || t.Target.IsGpu != like.IsGpu || t.Target.Width < pw || t.Target.Height < ph) continue;
                if (!t.Claimed) continue;
                // GPU'da alt bölge görüntüsü (SKImage.Subset) bağlam ister ve null döner: GPU'da yalnız TAM boyutlu ölü doku yeniden kullanılır
                if (like.IsGpu && (t.Target.Width != pw || t.Target.Height != ph)) continue;
                if (best == null || (long)t.Target.Width * t.Target.Height > (long)best.Target.Width * best.Target.Height) best = t;
            }
            if (best == null)
                best = _passPool.FirstOrDefault(t => !t.Used && !t.Claimed && t.Target.IsGpu == like.IsGpu && t.Target.Width == pw && t.Target.Height == ph);
            if (best != null) { best.Used = true; best.Claimed = true; return best; }
            var nt = new PassTex { Target = like.CreateSibling(pw, ph), Used = true, Claimed = true };
            _passPool.Add(nt);
            return nt;
        }

        private static void Copy(RenderTarget source, RenderTarget destination)
        {
            using (var scope = destination.Draw())
            using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
            using (SKImage image = source.Snapshot())
            {
                scope.Canvas.DrawImage(image, 0, 0, paint);
            }
        }

        /// <summary>
        /// GPU'da shader derlenmezse Skia çizimi sessizce atlar (hedef değişmez). İlk kullanımda 4x4'lük sentinel renkli bir yüzeye çizip bakarız:
        /// sentinel aynen duruyorsa shader GPU'da çalışmıyor demektir → GpuException (çağıran CPU'ya düşer; siyah/bozuk kare üretilmez).
        /// </summary>
        private static void ProbeShader(CompiledEffect fx, RenderTarget like)
        {
            using (SKShader shader = fx.Build())
                ProbeShaderObject(shader, like, null);
        }

        private static void ProbeShaderObject(SKShader shader, RenderTarget like, string what)
        {
            using (RenderTarget probe = like.CreateSibling(4, 4))
            {
                probe.Clear(Sentinel);
                using (var scope = probe.Draw())
                using (var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src })
                    scope.Canvas.DrawRect(0, 0, 4, 4, paint);
                if (IsUntouched(probe)) throw new GpuException("Efekt GPU'da çizilemedi" + (what != null ? " (" + what + ")" : "") + " (shader GPU'da derlenmemiş olabilir).");
            }
        }

        private void ProbeBlender(bool screen, float mix, RenderTarget like)
        {
            using (RenderTarget probe = like.CreateSibling(4, 4))
            {
                probe.Clear(Sentinel);
                using (SKBlender blender = _linear.Build(screen, mix))
                using (var scope = probe.Draw())
                using (var paint = new SKPaint { Color = SKColors.White, Blender = blender })
                    scope.Canvas.DrawRect(0, 0, 4, 4, paint);
                if (IsUntouched(probe)) throw new GpuException("Lineer karışım blender'ı GPU'da çizilemedi.");
            }
        }

        private static bool IsUntouched(RenderTarget probe)
        {
            var px = new byte[4 * 4 * 4];
            probe.ReadBytes(px);
            for (int i = 0; i < px.Length; i += 4)
                if (px[i] != Sentinel.Blue || px[i + 1] != Sentinel.Green || px[i + 2] != Sentinel.Red || px[i + 3] != 255) return false;
            return true;
        }

        private static void Ensure(ref SKBitmap bmp, int w, int h)
        {
            if (bmp != null && bmp.Width == w && bmp.Height == h) return;
            if (bmp != null) bmp.Dispose();
            bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        }

        private static void CopyToBitmap(byte[] src, SKBitmap bmp)
        {
            int rowBytes = bmp.Width * 4;
            IntPtr dst = bmp.GetPixels();
            if (bmp.RowBytes == rowBytes)
            {
                Marshal.Copy(src, 0, dst, rowBytes * bmp.Height);
                return;
            }
            for (int y = 0; y < bmp.Height; y++)
                Marshal.Copy(src, y * rowBytes, dst + y * bmp.RowBytes, rowBytes);
        }

        private static void CopyFromBitmap(SKBitmap bmp, byte[] dst)
        {
            int rowBytes = bmp.Width * 4;
            IntPtr src = bmp.GetPixels();
            if (bmp.RowBytes == rowBytes)
            {
                Marshal.Copy(src, dst, 0, rowBytes * bmp.Height);
                return;
            }
            for (int y = 0; y < bmp.Height; y++)
                Marshal.Copy(src + y * bmp.RowBytes, dst, y * rowBytes, rowBytes);
        }

        /// <summary>Zincirin kendi yüzeylerini bırakır. Efektleri (CompiledEffect) bırakmaz; onlar sahibine aittir.</summary>
        public void Dispose()
        {
            if (_pingA != null) { _pingA.Dispose(); _pingA = null; }
            if (_pingB != null) { _pingB.Dispose(); _pingB = null; }
            if (_gpuIn != null) { _gpuIn.Dispose(); _gpuIn = null; }
            if (_gpuOut != null) { _gpuOut.Dispose(); _gpuOut = null; }
            foreach (PassTex t in _passPool) t.Target.Dispose();
            _passPool.Clear();
            if (_byteIn != null) { _byteIn.Dispose(); _byteIn = null; }
            if (_byteOut != null) { _byteOut.Dispose(); _byteOut = null; }
            if (_linear != null) { _linear.Dispose(); _linear = null; }
        }
    }
}
