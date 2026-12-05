# E · Kod tabanı taşınabilirlik denetimi (2026-12-06, Sonnet salt-okuma denetimi; BM kaydetti)

> Sayılar wc -l / Grep / kısmi okuma ile; hiçbir şey derlenmedi ya da çalıştırılmadı. SkSL'in RN-Skia/Flutter'da çalışması koddan yapılan tahmindir, denenmedi.

## 1. Boyutlar ve bağımlılıklar (hepsi net48; Effects/Engine LangVersion 7.3)

| Proje | .cs satır | Dosya | Bağımlılık |
|---|---|---|---|
| Entities | 244 | 11 | yok |
| Helpers | 677 | 10 | System.Configuration, System.Windows.Forms (MessageHelper.cs:1) |
| DAL | 1 254 | 11 | System.Data.SqlClient (DbConnectionFactory.cs:4) |
| BLL | 2 968 | 13 | Newtonsoft, Microsoft.VisualBasic, Effects, DAL |
| **Effects** | 5 599 | 27 | SkiaSharp 3.116.1, Newtonsoft |
| **Video** | 4 416 | 25 | Newtonsoft |
| **Engine** | 22 644 | 90 | Newtonsoft, Effects, Video |
| UI | 40 356 | 142 | SkiaSharp.Views.WindowsForms, WinForms, BLL, Engine |
| vfxcli / vfxmcp | 1 243 / 1 480 | 3 / 4 | Engine (+ MCP SDK) |
| Sandbox'lar | ≈ 46 800 | ≈ 128 | — |

Taşınabilir çekirdek (Effects + Video + Engine) ≈ 32 700 satır. UI (40 k) ve Helpers/DAL/BLL (≈ 4,9 k) taşınmaz.

## 2. Windows/net48 bağları
- **Effects** neredeyse temiz: WinForms/Process/Registry yok. Tek Windows izi RenderTarget.cs iş parçacığı denetimi (112–116). Gömülü kaynak okuma .NET 8'de aynen çalışır.
- **Engine UI ve DB'den gerçekten bağımsız** (SqlClient/BLL/DAL/UI araması boş; csproj yalnız Effects + Video). Windows bağları:
  - `Render/Gpu/GpuDevice.cs:225-236`: user32/gdi32/opengl32 P/Invoke ile WGL bağlamı. Telefonda yeniden yazılır.
  - `Preview/PreviewPlayer.cs:51`: WaveOutAudioOutput (winmm). Enjekte edildiği için değiştirmesi kolay.
  - `%LOCALAPPDATA%` ve `Path.GetTempPath()` kullanımları (RenderLog.cs:26, RenderService.Compose.cs:96, ProjectLint.cs:466).
  - Doğrudan Thread kullanımı (PreviewPlayer, PreviewAudio, ThumbnailRenderer); async/await yok.
  - Proje belgesindeki medya yolları mutlak Windows yolu. Göreli yol ya da URI olmalı.
- **Video** en Windows'lu katman: ChildProcessJob (Job Object), PowerThrottling, AudioOutput (winmm), FfmpegProcess (ProcessStartInfo, Console.InputEncoding), FfmpegLocator.
- .NET 8 engelleri:
  - SkiaSharp'ın mobil paketleri.
  - GpuDevice yeniden yazımı.
  - Video katmanı.
  - Newtonsoft .NET 8'de de çalışır. C# 7.3 kodu .NET 8'de olduğu gibi derlenir.

## 3. Video katmanı ve ffmpeg
- Tüm medya erişimi ffmpeg/ffprobe sürecine bağlı:
  - FrameReader (rawvideo BGRA pipe), FrameWriter (libx264, stdin), MediaImporter (CFR libx264 kopya), AudioReader (s16le, atempo).
  - MediaStrips, ReverseProxy, GifEncoder, SceneDetector, VideoInfo, FfmpegCapabilities.
- **Ses analizi:**
  - Vuruş/BPM/onset **saf C#**: AudioAnalyzer 455 satır, BeatTracker 448, Fft 93. Girdi PCM; PCM kaynağı değişince DSP olduğu gibi taşınır.
  - Sessizlik (`silencedetect`) ve LUFS (`ebur128`) **ffmpeg filtresi** (FfmpegAudioFilters.cs:36, 90). C#'a yeniden yazılmalı: sessizlik kolay, ebur128 orta.
- **Soyutlamalar:**
  - Var: IAudioSource/IAudioStream, IAudioOutput, IEffectSource, IGpuTargets.
  - **Yok:** IFrameSource, IFrameSink, IMediaProbe, IMediaImporter. Bu sınıflar doğrudan `new` ile çağrılıyor: RenderService.cs:153, 271-272; RenderService.Compose.cs:228; ThumbnailRenderer.cs:410; VideoClipSource.cs:109; PreviewPlayer.cs:895; AnalysisCache.cs:70, 73, 113; AnalysisReports.cs:68.

## 4. SkSL efektleri
- 128 .sksl (94 efekt + 25 geçiş + 8 üretici + `_prelude`), 7 568 satır.
- Uniform türleri: float 928, float2 98, half3 51, shader 221.
  - Hiç yok: int, matris, dizi uniform, `while`, `switch`, `sk_FragCoord`, colorFilter, blender.
  - `for` 10 satırda. `image.eval` 189 kez. Giriş imzası `half4 main(float2 p)`.
- Motorun eklediği uniform'lar: uResolution, uTime, uDuration, uProgress, uEnv, uIntensity, uSeed, uFrame, uScale, uPassScale.
- Prelude: hash/noise, SDF, luma ve tamsayı hash fonksiyonları (GPU ile CPU aynı sonucu versin diye). Motor bu metni her efektin başına ekler (EffectCompiler.cs:78, 103).
- Özel işaretler:
  - Dosya başında `/*{…}*/` JSON başlığı.
  - Parametre satırlarında `// @label @unit @min @max @default @dice @desc` (528 kullanım).
  - `// @pass ad scale=… in=…` çok geçişli bölüm başlığı (88 kullanım; en çok 8 geçiş, 3 girdi).
- **RN-Skia:** aynı SkSL dilini kullandığı için shader gövdeleri büyük olasılıkla değişmeden çalışır (denenmedi).
  - Prelude başa eklenmeli.
  - Çocuk shader ve ara yüzey bağlantıları RN-Skia tarafında yeniden kurulmalı.
  - **Risk:** `LinearBlend.cs` bir SKRuntimeBlender kullanıyor (59-62). RN-Skia'da karşılığı belirsiz; yoksa bir shader geçişi olarak yeniden yazılır.
- Yeniden yazılacak C# motor kodu: Effects'in ~5 600 satırından ≈ 3 500'ü.
  - EffectDescriptor 724, EffectChain 461, EffectPass 205, CompiledEffect 206, EffectCompiler 145, TransitionRenderer 129, EnvelopeSpec 261, Easing 297.
- **Flutter/GLSL:** ters yönde çevirici yok (GlslConverter yalnız GLSL→SkSL). 128 dosya elle çevrilir: half→mediump, `image.eval`→`texture`, y ekseni farkı. Çok geçiş elle yönetilir.

## 5. Komut katmanı ve proje biçimi
- CommandRegistry'de 58 komut, 8 kısmi sınıfta. Her komutun JSON argüman şeması var; `ListJson` komut kataloğunu makinece okunur olarak verir.
- Boyut:
  - Komut uygulamaları ≈ 6 200 satır.
  - ProjectDocument, göç kodu ve model ≈ 3 700 satır.
  - EditorSession 497 satır.
  - Toplam ≈ 10 000 satır. TypeScript ya da Kotlin'e yeniden yazımı ≈ 8–12 bin satır tutar.
- **Şartname değeri yüksek:** PROJE_BICIMI.md (407 satır), EFEKT_YAZMA.md (728), VFXCLI.md, MCP.md, PAKET_BICIMI.md. Eksik: biçimi makinece doğrulayan bir JSON Schema.

## 6. Testler
- Altın kareler: 47 PNG (±2, %99,9). Görüntü verisi platformdan bağımsız. Mobil GPU'da tolerans gevşetilmeli.
- Sentetik müzik: SynthMusic.cs (560 satır, 8 senaryo). Beklenen vuruşlar kodla üretiliyor; başka platformda kullanmak için WAV + beklenen vuruş JSON'u olarak dışa aktarılmalı (küçük iş).
- EngineSandbox (≈ 8 100 satır) komutların JSON girdi/çıktısını sınıyor. Beklenen değerler başka dilde yeniden kullanılabilir.

## 7. Arayüz metinleri
- Türkçe dize sayısı: çekirdekte (Engine+Effects+Video) ≈ 2 496, UI+BLL'de ≈ 2 255.
- .resx yok, yerelleştirme altyapısı yok. ErrorCodes/EngineError kod tabanlı bir yerelleştirmeye başlangıç olabilir.

## 8. Okul/ticari ayrımı
- Engine/Effects/Video giriş, SQL, BLL ya da DAL bilmez. vfxcli ve vfxmcp DB'siz çalışıyor.
- Tek bağ UI'da: EditorForm.cs:137, 145 (BllEditorLibrary, EditorEffectSource) ve AdminMainForm.cs:16. Editörde BLL/CurrentSession yalnız 3 dosyada geçiyor.
- **Okul sürümü = UI+BLL+DAL; ticari çekirdek = Engine+Effects+Video.**

## Taşınabilirlik özeti

| Bileşen | C# .NET 8 + Skia | React Native + RN-Skia | Flutter | Yerel Kotlin/Swift |
|---|---|---|---|---|
| .sksl dosyaları | aynen | küçük uyarlama (prelude, blender) | yeniden yazım (GLSL) | küçük uyarlama / ayrı |
| Effects C# motoru (~3,5 k) | küçük uyarlama (GPU bağlamı) | yeniden yazım | yeniden yazım | yeniden yazım |
| Engine model + komutlar (~10 k) | küçük uyarlama (yollar) | yeniden yazım (şartname hazır) | yeniden yazım | yeniden yazım |
| GpuDevice (WGL) | yeniden yazım | gerekmez | gerekmez | gerekmez |
| Video (ffmpeg) | yeniden yazım (platform kodekleri) | yeniden yazım | yeniden yazım | yeniden yazım |
| Ses DSP (FFT/BeatTracker) | aynen | yeniden yazım (~1 k) | yeniden yazım | yeniden yazım |
| Sessizlik/LUFS | yeniden yazım | yeniden yazım | yeniden yazım | yeniden yazım |
| UI (WinForms 40 k) | yeniden yazım | yeniden yazım | yeniden yazım | yeniden yazım |
| Biçim belgeleri, altın PNG'ler | aynen | aynen | aynen | aynen |

## En büyük 5 engel
1. **Medya katmanı ffmpeg sürecine bağlı ve soyutlanmamış.** IFrameSource/IFrameSink yok, çağrılar `new` ile dağınık.
2. **GPU bağlamı Windows'a özgü** (WGL).
3. **Hız bütçesi masaüstüne göre ayarlı.** Telefon için çözünürlük ve efekt bütçesi yeniden ölçülmeli; 88 `@pass` kullanımı ara yüzey belleği ister.
4. **Özel blender (LinearBlend) ve çok geçiş bağlantısı** her hedefte yeniden kurulmalı.
5. **WinForms arayüzü taşınmaz** ve çekirdekteki ≈ 2 500 Türkçe mesajın yerelleştirme altyapısı yok.

Denetçinin sonucu: en az iş C# + .NET 8 + SkiaSharp yolunda. RN-Skia'da shader'lar korunur ama 10 k+ satır motor TypeScript'e yeniden yazılır. Flutter en pahalısı. Kesin karar için önce küçük deney: gaussblur (çok geçiş) + LinearBlend karşılığı hedef yığında.
