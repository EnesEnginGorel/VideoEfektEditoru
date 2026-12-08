# G74 · Medya soyutlaması: kare okuyucu / yazıcı / medya bilgisi arayüzleri (Dalga T1)

| Alan | Değer |
|---|---|
| Faz / Gün | Dalga T1 (ticari/mobil hazırlık), öğrenci onayı 2026-12-06 |
| Bağımlılık | 03d2a6d (D9-2 parti 1 ✅, BM strict GEÇTİ) |
| Tahmini boyut | orta |
| Durum | 🔨 worker'da |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Önce oku
1. C:\Proje\_PLANLAMA\GOREVLER\_DALGA_T1_ORTAK.txt (ortak kurallar + BAĞLAM KURALI + dosya sahipliği). Senin satırın: "G74".
2. C:\Proje\CLAUDE.md (kurallar + tuzaklar: kare tamponları yeniden kullanılır, iş parçacığı, fps rasyonel, belirlenimlilik).
3. MyProject.Video\FrameReader.cs, FrameWriter.cs, VideoInfo.cs (yalnız public üyeler + kurucular; Grep -n "public"), MediaImporter.cs (yalnız Import/Plan/CacheKey/SourceHint imzaları).
4. Çağrı yerleri (yalnız bu satırların ± 40 satırı): RenderService.cs:153, 271–272 · RenderService.Compose.cs:228 · ThumbnailRenderer.cs:410 ·
   VideoClipSource.cs:109 · PreviewPlayer.cs:895 · AnalysisCache.cs:70, 113 · AnalysisReports.cs:68.
Aynı anda G75 (MyProject.Video\Analysis\: sessizlik/LUFS) çalışıyor; onun dosyalarına dokunma.

## Görev — neden
Editörü ileride telefona taşıyacağız. Telefonda ffmpeg süreci çalıştırılamaz; video Android'de MediaCodec, iOS'ta AVFoundation ile okunup yazılır.
Bugün motor (Engine) ffmpeg sınıflarını doğrudan `new FrameReader(...)`, `new FrameWriter(...)`, `VideoInfo.Probe(...)`, `MediaImporter.Import(...)` ile çağırıyor.
Bu görevde bunları küçük arayüzlerin arkasına alıyoruz: ffmpeg bunların BİR uygulaması olur, telefon sonra başka bir uygulama yazar. Davranış hiç değişmez.

## A. Arayüzler — YENİ MyProject.Video\Media\
Engine'in BUGÜN kullandığı üyelerden türet (fazlasını ekleme):
- `IFrameSource : IDisposable` — Width, Height, Fps, FrameSizeBytes, FramesRead, StartSeconds, EndOfStream, LastError,
  `bool ReadFrame(byte[] buffer)` (tampon dışarıdan, yeniden kullanılır), `double TimeOfFrame(long)`, `FrameReadOutcome Finish(long expectedFrames = -1, ...)`.
- `IFrameSink : IDisposable` — Width, Height, Fps, FrameSizeBytes, FramesWritten, LastError, `void WriteFrame(byte[] bgra)`, `void Finish()`.
- `IMediaProbe` — `VideoInfo Probe(string path)`.
- `IMediaImporter` — `ImportResult Import(string sourcePath, IProgress<double> progress, CancellationToken ct)` (+ Engine'in kullandığı `SourceHint` gibi metinler gerekiyorsa).
- `IMediaBackend` — hepsini bir araya getiren fabrika:
  `IFrameSource OpenReader(string path, int w, int h, FrameRate fps, double startSeconds, string sourceColorSpace)`,
  `IFrameSink OpenWriter(string outputPath, int w, int h, FrameRate fps, string audioSourcePath, EncodeOptions encode)`,
  `IMediaProbe Probe { get; }`, `IMediaImporter Importer { get; }`, `string Name { get; }` (ör. "ffmpeg").
- `FfmpegMediaBackend : IMediaBackend` — bugünkü sınıfları SARAR. FrameReader/FrameWriter'a `: IFrameSource` / `: IFrameSink` eklemek
  dosyalarına dokunmayı gerektirir — o dosyalar senin sahipliğinde DEĞİL; bu yüzden ince bağdaştırıcı (adapter) sınıflar yaz (Media\FfmpegFrameSource.cs vb.).
  `MediaBackends.Default` = tek, değişmez (readonly) FfmpegMediaBackend örneği. Değiştirilebilir küresel durum YOK (CLAUDE.md: paylaşılan değişebilir durum yok).

## B. Engine çağrı yerleri
- RenderService, ThumbnailRenderer, VideoClipSource, PreviewPlayer: `IMediaBackend` alır (kurucuya ya da mevcut seçenek nesnesine isteğe bağlı parametre;
  verilmezse `MediaBackends.Default`). Mevcut public kurucular/imzalar AYNEN kalır (UI, vfxcli, vfxmcp, sandbox'lar değişmeden derlenir).
- AnalysisCache.cs:113 (`VideoInfo.Probe`) ve AnalysisReports.cs:68 (`MediaImporter.Import`) aynı yolla backend'den. AnalysisCache.cs:70 `SceneDetector` ŞİMDİLİK ffmpeg'de kalır
  (sahne bulma ayrı bir iş; raporda "sonraki adım" listesine yaz).
- Kapsam DIŞI (dokunma, yalnız raporda envanter): MediaStrips, ReverseProxy, GifEncoder, SceneDetector, AudioReader/IAudioSource (ses zaten soyut), UI'daki çağrılar
  (EditorForm, ExportDialog) — bunlar varsayılan ffmpeg ile çalışmaya devam eder.

## C. Kanıt — YENİ tools\EngineSandbox\Program.G74.cs
- `SyntheticMediaBackend` (yalnız test, sandbox içinde): ffmpeg'siz, bellekte çalışır. Okuyucu her karede belirlenimli bir desen üretir
  (ör. kare numarası + konuma göre degrade; System.Random YASAK), yazıcı kareleri sayar ve her karenin hash'ini tutar, Probe sabit bir VideoInfo döner
  (ör. 640×360, 30000/1001 fps, 3 sn), Importer yolu olduğu gibi döner.
- Kontroller (GEÇTİ/KALDI):
  1. Efektli bir proje (ör. shake + flash + bir geçiş) sentetik backend ile dışa aktarılır: ffmpeg süreci HİÇ başlamaz
     (süreç sayacı ya da backend çağrı sayacıyla kanıtla), yazılan kare sayısı = beklenen (29.97'de kayma yok), her kare boş değil.
  2. Aynı proje iki kez → kare hash dizileri bayt bayt aynı (belirlenimlilik).
  3. Tek kare render'ı (RenderFrame/önizleme yolu) sentetik backend'den okur.
  4. Varsayılan yol: backend verilmeyen eski çağrı hâlâ FfmpegMediaBackend kullanır (Name == "ffmpeg").
  5. bilerek-boz: sentetik okuyucu 10. karede false dönerse dışa aktarma anlaşılır hatayla durur (yarım dosya/yarım sonuç yok), kod mevcut hata kodlarından.
- Davranış korunur: EngineSandbox (hepsi), RenderSandbox, EffectsSandbox (altın kareler), VideoSandbox, TimelineSandbox, McpSandbox, ExportUiSandbox aynen GEÇTİ.

## D. Belge — YENİ docs\MEDYA_KATMANI.md (kısa, ≤ 120 satır)
Arayüzler ne, neden var, ffmpeg uygulaması nerede, telefon uygulaması yazacak biri neyi uygulamalı (sözleşme: BGRA, satır adımı = genişlik×4, fps rasyonel,
seek doğruluğu, Finish'in anlamı), hangi parçalar hâlâ ffmpeg'e bağlı (envanter tablosu: sınıf → kim kullanıyor → telefonda karşılığı).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata, yeni uyarı yok
- [ ] Engine'de `new FrameReader`/`new FrameWriter`/`VideoInfo.Probe`/`MediaImporter.Import` doğrudan çağrısı kalmadı (yalnız FfmpegMediaBackend içinde); Grep çıktısını rapora koy
- [ ] G74 kontrolleri 1–5 GEÇTİ; listelenen sandbox'lar aynen GEÇTİ
- [ ] docs\MEDYA_KATMANI.md yazıldı

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, maddeler ✅/❌, sandbox özetleri, `git status --short`,
"hâlâ ffmpeg'e bağlı olanlar" envanteri, sorunlar/tahminler, öğrenciye 3–6 cümlelik "Ne öğrendik?" (arayüz + bağdaştırıcı fikri, neden davranış değişmedi).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İnceleme: imza korunumu (UI/vfxcli derleniyor mu), küresel değişebilir durum yok mu, sentetik backend gerçekten ffmpeg'siz mi (süreç sayısı), tampon yeniden kullanımı bozulmadı mı.
- Sonraki adım (T2 adayı): SceneDetector + MediaStrips + ReverseProxy + AudioReader'ı da backend'e almak; sonra telefon deneyinde Android MediaCodec uygulaması.

---

## WORKER RAPORU
**Durum: BİTTİ** (ilk worker kullanım sınırına takıldı; devam oturumu 2026-12-08 derledi, G74-1b'yi ve bütün sandbox'ları koştu, raporu tamamladı. Kod baştan yazılmadı; devam oturumunda kaynak değişikliği YOK.)

### Değişen / yeni dosyalar (yalnız G74)
- YENİ `MyProject.Video\Media\`: `IMediaBackend.cs` (IFrameSource, IFrameSink, IMediaProbe, IMediaImporter, IMediaBackend, MediaBackends.Default = readonly tek örnek), `FfmpegMediaBackend.cs`, `FfmpegFrameSource.cs` (FrameReader/FrameWriter/VideoInfo/MediaImporter için ince bağdaştırıcılar). Video.csproj değişmedi (SDK globbing).
- Engine: `Render\RenderService.cs` (`ExportOptions.Media`, `RenderFrameToPng(..., media = null)`), `RenderService.Compose.cs`, `ThumbnailRenderer.cs` (+ yeni kurucu), `VideoClipSource.cs` (+ yeni kurucu), `Preview\PreviewPlayer.cs` (+ yeni kurucu), `Analysis\AnalysisCache.cs` (Probe satırı + isteğe bağlı `media` parametresi; SilenceDetector/LoudnessMeter satırları DEĞİŞMEDİ), `Analysis\AnalysisReports.cs` (Import + SourceHint satırları).
- BM onayıyla: `Render\Compositor.cs` (`public IMediaBackend Media { get; set; }` → VideoClipSource'a geçer), `Keying\KeyColorService.cs` (`EstimateForClip(..., mediaBackend = null)`).
- YENİ `tools\EngineSandbox\Program.G74.cs` (SyntheticMediaBackend + kontroller) ve `tools\EngineSandbox\Program.cs`'te tek satır `T_G74();`.
- YENİ `docs\MEDYA_KATMANI.md` (58 satır).
- Tüm public imzalar korundu: yalnız sona varsayılanlı parametre ya da ek kurucu eklendi (UI, vfxcli, vfxmcp, sandbox'lar değişmeden derleniyor).

### Maddeler
- ✅ `dotnet build MyProject.sln` → 0 Hata, 0 Uyarı.
- ✅ Engine'de doğrudan çağrı kalmadı. Grep (`new FrameReader|new FrameWriter|VideoInfo\.Probe|MediaImporter\.(Import|SourceHint)`, `MyProject.Engine\**\*.cs`) → **boş çıktı**.
- ✅ G74-1 (tek klip, efektli, 90 kare @ 30000/1001, ffmpeg yok), ✅ G74-1b (çok klipli + geçişli Compositor yolu: 2 klip kaynağı + 1 yazıcı altyapıdan açıldı, iki kez bayt bayt aynı, tek kare de altyapıdan), ✅ G74-2 belirlenimlilik (+ bilerek-boz: kısmi aralık aynı özetleri vermez), ✅ G74-3 tek kare PNG sentetikten, ✅ G74-4 varsayılan = "ffmpeg" ve gerçek ffmpeg ile çalışıyor, ✅ G74-5 10. karede kesik okuma → MEDIA_DECODE_FAILED, yarım çıktı yok.
- ✅ docs\MEDYA_KATMANI.md yazıldı.

### Sandbox özetleri (devam oturumu, tek tek `dotnet run --no-build`)
| Sandbox | Sonuç |
|---|---|
| EngineSandbox | TÜM KONTROLLER GEÇTİ (1681) |
| RenderSandbox | TÜM KONTROLLER GEÇTİ (854) |
| TimelineSandbox | TÜM KONTROLLER GEÇTİ (82) |
| EffectsSandbox | TÜM KONTROLLER GEÇTİ (1432, altın kareler dahil; yalnız "UYARI (yavaş)" satırları, strict değil) |
| VideoSandbox | TÜM KONTROLLER GEÇTİ (G75c'nin o anki hâliyle) |
| McpSandbox | TÜM KONTROLLER GEÇTİ (142) |
| ExportUiSandbox | TÜM KONTROLLER GEÇTİ (116) |
check.ps1 ve EditorUiSandbox koşulmadı (görev gereği).

### Sorunlar / tahminler
- **RenderSandbox'ın önceki 2 KALDI'sı** (`vfxcli new (3 sahneli video)`, `--add-markers`) yeniden üretilemedi: temiz derlemeden sonra 854/854 GEÇTİ. G74 kaynaklı değil; büyük olasılıkla o sırada eşzamanlı derleme/eski vfxcli exe'si (ya da aşağıdaki çakışma).
- **Eşzamanlı sandbox çakışması (G74 dışı, BM bilgisi):** ilk EngineSandbox koşum, aynı anda çalışan başka bir EngineSandbox süreci (öteki worker) ile `%TEMP%\EngineSandbox` klasörünü paylaştığı için G65-C58'de "No such file" istisnasıyla KALDI verdi; o süreç bitince yeniden koşum 1681/1681 GEÇTİ. Sandbox'lar sabit temp klasörü kullandığından iki worker aynı sandbox'ı aynı anda koşmamalı (ya da klasöre süreç kimliği eklenmeli — BM'den istek/öneri).
- `.gitignore` değişikliği G74'ün değil (BM galeri satırı).

### Hâlâ ffmpeg'e bağlı (envanter; ayrıntı docs\MEDYA_KATMANI.md)
SceneDetector (AnalysisCache.cs:70, sonraki adım), MediaStrips (zaman çizgisi şeritleri), ReverseProxy/ReverseSources (ters klip çalışma kopyası), GifEncoder, AudioReader/FfmpegAudioSource (ses zaten IAudioSource ile soyut), UI'daki doğrudan çağrılar (EditorForm, ExportDialog) — hepsi varsayılan ffmpeg ile aynen çalışır.

### `git status --short` (devam oturumu sonu)
```
 M .gitignore                                   (G74 değil)
 M MyProject.Engine/Analysis/AnalysisCache.cs
 M MyProject.Engine/Analysis/AnalysisReports.cs
 M MyProject.Engine/Keying/KeyColorService.cs
 M MyProject.Engine/Preview/PreviewPlayer.cs
 M MyProject.Engine/Render/Compositor.cs
 M MyProject.Engine/Render/RenderService.Compose.cs
 M MyProject.Engine/Render/RenderService.cs
 M MyProject.Engine/Render/ThumbnailRenderer.cs
 M MyProject.Engine/Render/VideoClipSource.cs
 M MyProject.Video/Analysis/AudioAnalyzer.cs      (G75)
 M MyProject.Video/Analysis/FfmpegAudioFilters.cs (G75)
 M _PLANLAMA/... , docs/ANALIZ.md                 (BM / G75)
 M tools/EngineSandbox/Program.cs
 M tools/VideoSandbox/Program.cs                  (G75)
?? MyProject.Video/Analysis/EbuR128.cs, PcmSilence.cs (G75)
?? MyProject.Video/Media/
?? docs/MEDYA_KATMANI.md
?? tools/EngineSandbox/Program.G74.cs
?? tools/VideoSandbox/Program.G75.cs              (G75)
?? _PLANLAMA/... (görev dosyaları, galeri vb.)
```

### Ne öğrendik?
Motor artık ffmpeg sınıflarını doğrudan `new` ile çağırmıyor; küçük arayüzlerle (kare okuyucu, kare yazıcı, medya bilgisi, içe aktarıcı) konuşuyor. ffmpeg bu arayüzlerin yalnızca bir uygulaması ve mevcut sınıflara dokunmadan ince "bağdaştırıcı" (adapter) sınıflarla sarıldı. Davranış değişmedi, çünkü bağdaştırıcılar çağrıyı olduğu gibi yönlendiriyor ve hiçbir şey verilmezse varsayılan hep ffmpeg; bunu bütün sandbox'ların (altın kareler dahil) aynen geçmesi kanıtlıyor. Testteki sentetik altyapı, ffmpeg hiç çalışmadan bütün dışa aktarmanın yürüdüğünü gösterdi: telefonda yalnızca Android/iOS'a özgü okuyucu-yazıcıyı yazmak yeterli olacak.

---

## BAŞMÜHENDİS İNCELEMESİ
_(BM, 2026-12-08)_ — Sonuç: ✅ onay (strict koşusu sonucu SESSION_LOG Oturum 22'de).
- İmzalar korunmuş (yalnız varsayılanlı parametre / ek kurucu), küresel durum yalnız `readonly` (MediaBackends.Default, ProbeImpl/ImporterImpl), Compositor.Media → VideoClipSource. Engine'de doğrudan ffmpeg sınıfı çağrısı yok (worker Grep'i).
- G74-1b çok klipli + geçişli yol ffmpeg'siz: telefon için asıl gereken buydu.
- BM notu (worker önerisi, kabul): sandbox'lar sabit `%TEMP%\<Ad>Sandbox` kullanıyor → iki worker aynı sandbox'ı aynı anda koşunca yanlış KALDI. Kural: ortak dosyalara "aynı sandbox'ı aynı anda koşma; önce öteki worker'a bak" eklenecek (T2a'dan itibaren).
- Sonraki adım (T-sonra): SceneDetector, MediaStrips, ReverseProxy, AudioReader → backend.
