# Medya katmanı (IMediaBackend)

Amaç: Engine'in video okuma/yazma işini ffmpeg sınıflarına doğrudan bağlamamak. Telefonda ffmpeg süreci çalıştırılamaz;
Android'de MediaCodec, iOS'ta AVFoundation kullanılır. Bu yüzden ffmpeg, küçük arayüzlerin **bir uygulaması** olur; telefon başka bir uygulama yazar.
Davranış değişmez: varsayılan her yerde ffmpeg'dir ve çıktılar bayt bayt aynıdır.

## Arayüzler (`MyProject.Video\Media\IMediaBackend.cs`)

| Arayüz | Ne yapar | ffmpeg uygulaması |
|---|---|---|
| `IFrameSource` | Videodan ham kare okur (`ReadFrame(tampon)`, `Finish`) | `FfmpegFrameSource` → `FrameReader` |
| `IFrameSink` | Ham kareleri videoya yazar (`WriteFrame`, `Finish`) | `FfmpegFrameSink` → `FrameWriter` |
| `IMediaProbe` | Dosya üstbilgisi (`VideoInfo`) | `VideoInfo.Probe` (ffprobe) |
| `IMediaImporter` | Çalışma kopyası (sabit fps, 0° döndürme, SDR bt709) | `MediaImporter.Import` |
| `IMediaBackend` | Hepsinin fabrikası (`OpenReader`, `OpenWriter`, `Probe`, `Importer`, `Name`) | `FfmpegMediaBackend` |

`MediaBackends.Default` = tek, değişmez `FfmpegMediaBackend` örneği. Değiştirilebilir küresel durum YOKTUR:
başka altyapı verilmek istenirse **kurucuya / seçeneğe** geçirilir; verilmezse `Default`.

Nereden verilir: `ExportOptions.Media`, `RenderService.RenderFrameToPng(..., media)`, `PreviewPlayer(..., backend, media)`,
`ThumbnailRenderer(effects, media)`, `AnalysisCache.Compute/GetOrCompute(..., media)`, `AnalysisInput.Open(..., mediaBackend)`.
Eski imzalar aynen durur.

## Telefon uygulaması neyi yerine getirmeli (sözleşme)

- **Piksel biçimi:** BGRA, 8 bit (B,G,R,A bayt sırası); satır adımı = `Width * 4` (boşluk/hizalama bayrağı yok); `FrameSizeBytes = Width*Height*4`.
- **Tampon:** çağıran verir ve yeniden kullanır; uygulama tamponu saklamaz, kare başına `new byte[]` yapmaz.
- **Kare hızı rasyonel** (`FrameRate {Num, Den}`); n. kare = `StartSeconds + n*Den/Num` sn. Kaynak değişken hızlıysa bile kareler SABİT ızgarada verilir.
- **Boyut:** `OpenReader` istenen `width×height`'a ölçekler (görüntü boyutu: döndürme ve SAR uygulanmış). Telefon videosunun dönüş bilgisi okuyucunun içinde çözülür.
- **Seek doğruluğu:** `startSeconds`'ten başlayan İLK kare, o saniyeyi içeren karedir (önceki anahtar kareden değil, tam kareye kadar çözülerek). Aynı girdi + aynı start = aynı kare.
- **Renk:** `sourceColorSpace` ("bt709" ya da null = bt709 varsay) matris dönüşümü içindir; çıktı hep SDR BT.709.
- **`ReadFrame` false = akış bitti** (normal son, hata ya da kesik dosya olabilir). Ayrımı `Finish(expectedFrames)` yapar:
  `FrameReadOutcome` (çıkış kodu, okunan/beklenen kare, hata metni). Beklenenden toleranstan fazla eksik kare = `Failed`.
  `Finish` yalnız akış bittikten sonra çağrılır; erken bırakmak için `Dispose`.
- **Yazıcı:** `Finish` dosyayı tamamlar (başarısızsa `InvalidOperationException`); `Finish` çağrılmadan `Dispose` = yarım dosya SİLİNİR.
  Çıktıyı önce `.part`'a yazıp bitince taşımak uygulamanın işidir.
- **Belirlenimlilik:** aynı kaynak + aynı istek = aynı bayt. Rastgelelik yok.
- **İş parçacığı:** bir okuyucu/yazıcı yalnız onu açan iş parçacığından kullanılır.

## Hâlâ ffmpeg'e bağlı olanlar (T2 adayları)

| Sınıf | Kim kullanır | Telefonda karşılığı |
|---|---|---|
| `Compositor` → `VideoClipSource` (çok klip/geçiş yolu) | Engine: çok klipli/dönüşümlü proje render'ı, önizleme, küçük resim | `VideoClipSource` artık `IMediaBackend` alır, ama `Compositor` bunu henüz iletmez (`new VideoClipSource(fps)` = varsayılan ffmpeg). Sonraki adım: Compositor'a altyapı geçirmek |
| `SceneDetector` | `AnalysisCache.Compute` (sahne kesmeleri) | MediaCodec kare farkı / histogram |
| `MediaStrips` | Zaman çizgisi film şeridi | arayüzden kare okuyucu ile |
| `ReverseProxy` / `ReverseSources` | Ters klip çalışma kopyası | kare kare geri okuma + yazma |
| `GifEncoder` | GIF dışa aktarma | saf C# ya da platform kodlayıcı |
| `AudioReader`, `FfmpegAudioSource` | Ses karıştırma, analiz | `IAudioSource` zaten soyut: telefon uygulaması yazar |
| Ses çıkışı kodlaması (`FrameWriter` içinde `-c:a aac`, `-shortest`, limiter) | Dışa aktarma sesi | `IFrameSink` uygulaması sesi kendi kodlar |
| UI: `EditorForm`, `ExportDialog` | `MediaImporter.Import`, ffmpeg çağrıları | UI telefonda zaten yeniden yazılır |
| `AnalysisCache` içindeki `AudioAnalyzer`, `SilenceDetector`, `LoudnessMeter` | Analiz | (G75: saf C#'a taşınıyor) |

## Test

`tools\EngineSandbox\Program.G74.cs` içinde `SyntheticMediaBackend` (bellekte, ffmpeg'siz): efektli projeyi dışa aktarır, kare sayısını/özetlerini
doğrular, tek kareyi okutur, varsayılanın ffmpeg olduğunu gösterir ve kesik okumada anlaşılır hata + yarım dosya olmadığını sınar.
Yeni bir altyapı (ör. Android) yazan kişi aynı örüntüyle kendi sınamasını kurabilir.
