# G34 · Zaman çizgisinde video küçük resim şeridi + ses dalga formu

| Alan | Değer |
|---|---|
| Dalga | M2-1 (G26…G34 paralel) |
| Bağımlılık | M1 ✅ |
| Boyut | orta |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
Önce C:\Proje\_PLANLAMA\GOREVLER\_M2_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G34'sün. Sonra oku: C:\Proje\docs\TASARIM.md, C:\Proje\MyProject.UI\Editor\Timeline\TimelineView.cs, MyProject.Video\FfmpegProcess.cs, FrameReader.cs,
MediaImporter.cs (önbellek klasörü ve anahtar kalıbı), tools\TimelineSandbox\Program.cs.

## Görev
CapCut/Premiere'deki gibi zaman çizgisinin video izinde karelerden oluşan küçük resim şeridi ve altında sesin dalga formu görünsün (K-029'da M2'ye bırakılmıştı).
Kullanıcı kesmeyi ve vuruşu GÖREREK efekt yerleştirsin.

### 1) MyProject.Video\MediaStrips.cs (yeni; efekt/Skia/UI bilmez)
- `ThumbnailStrip ExtractThumbnails(string path, int heightPx, int intervalMs, CancellationToken ct)`: tek ffmpeg süreci:
  `-i <yol> -an -vf "fps=1000/INTERVAL,scale=-2:H" -f rawvideo -pix_fmt bgra pipe:1`; kareler tek büyük tampona değil kare başı küçük byte[] (48 px yükseklikte
  ~ 85x48x4 = 16 KB → büyük nesne yığını sorunu yok). ThumbnailStrip { int Width, Height, IntervalMs; List<byte[]> Frames }. Genişlik = DisplayWidth/Height oranından
  (rotasyon tuzağı — CLAUDE.md), çift sayıya yuvarla.
- `Waveform ExtractWaveform(string path, int bucketsPerSecond, CancellationToken ct)`: `-i <yol> -vn -ac 1 -ar 8000 -f s16le pipe:1`; her kova için tepe |örnek|/32768
  (0–1) → float[]; ses yoksa boş (hata değil). Waveform { int BucketsPerSecond; float[] Peaks }.
- Önbellek: çalışma kopyasının yanında (MediaImporter'ın media klasörü) `<anahtar>.strip48.bin` ve `<anahtar>.wave100.bin` — basit ikili biçim (başlıkta sürüm +
  boyutlar); bozuksa yok sayıp yeniden üret. Anahtarı dosya yolu + boyut + değişme zamanından kendi hesapla (MediaImporter'a DOKUNMA — mevcut dosya).
- ffmpeg kalıbı: FfmpegProcess / Job Object / asenkron stderr / iptalde süreç ölür.

### 2) TimelineView (MyProject.UI\Editor\Timeline\ — sen sahibisin; EditorForm'a DOKUNMA, G26'nın)
- TimelineView bağlı oturumun belgesinden (doc.Media.Path) çalışma kopyasını kendisi bilir: medya yolu değişince arka planda (kendi tek arka plan iş parçacığı /
  Task, son istek kazanır, eski istek iptal) şerit (48 px, 500 ms aralık) ve dalga formu (100 kova/sn) yüklenir; bitince UI'ya Invoke ile verilir. UI donmaz.
- Video izi: küçük resimler yan yana, kesintisiz döşenir; yakınlaştırmaya göre her döşemeye en yakın zamanlı kare (yakınlaşınca aynı kare tekrarlanabilir,
  uzaklaşınca kare atlanır). Bitmap'leri bir kez oluştur ve önbellekle (her OnPaint'te byte[] → Bitmap yok). Yüklenirken mevcut düz iz + "küçük resimler
  hazırlanıyor…" ince yazı. İz yüksekliği mevcut LaneHeight'a göre; gerekiyorsa video izini 1.5× yap — yeni sabit piksel yazma, UiTheme belirteçleri.
- Ses izi: video izinin hemen altında yeni ince iz (UiTheme.RowHeight yüksekliği), dalga formu ortadan simetrik dikey çizgiler (her piksel sütunu için o
  aralıktaki en büyük tepe), renk UiTheme'den (MutedText ya da Accent'in soluk karışımı — UiTheme.Blend), iki temada okunur. Ses yoksa iz "ses yok".
- Bırakma, sürükleme, yapışma, kaydırma, yakınlaştırma davranışları AYNI kalır (mevcut TimelineSandbox kontrolleri geçer). Satır yükseklikleri değişirse
  isabet testleri (hit test) yeni yerleşime göre doğru.

### 3) Testler
- VideoSandbox (ORTAK, kendi Step'in, yalnız ekle): lavfi testsrc2 + sine (440 Hz, 0.5 genlik) 4 sn 1280x720 → şerit 8 kare (±1), yükseklik 48, genişlik 85±1;
  dalga formu 400 kova (±2), tepe ortalaması 0.5 ± 0.05; sessiz videoda boş dalga, hata yok; dikey (720x1280 transpose) videoda şerit genişliği 27±1;
  ikinci çağrı önbellekten (≤ 50 ms); bozuk önbellek dosyası → yeniden üretildi.
- TimelineSandbox (sahibisin): şerit yüklenince video izinde ≥ 5 farklı renkli döşeme (piksel örnekle), ses izinde dalga çizgileri; yakınlaştırma sonrası yeniden
  çizim; eski kontroller geçer. timeline*.png'ler iki temada yenilenir + screen_*.png (tools\Shared\ScreenCapture).
- Hız: 60 sn 1080p videoda şerit + dalga ilk üretim ≤ 4 sn (ölç, raporla; video: `ffmpeg -f lavfi -i testsrc2=size=1920x1080:rate=30 -f lavfi -i sine -t 60
  -c:v libx264 -g 15 -pix_fmt yuv420p -c:a aac` %TEMP%'e).

## Bitti sayılır
- [ ] check.ps1 çıkış 0 (paralel sahte KALDI'ları ayır)
- [ ] Yukarıdaki VideoSandbox ve TimelineSandbox kontrolleri GEÇTİ; screen_*.png'ler iki temada (yolları raporda)
- [ ] Sürüklerken OnPaint'te ayırma yok (Bitmap önbelleği) — raporda nasıl sağladığını yaz

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur (değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, sorunlar, tahminler, BM'den istekler) ve
öğrenciye 3–6 cümle "Ne öğrendik?": dalga formu neden "tepe" (ortalama değil), 8000 Hz neden yeterli, yakınlaştırmada kare seçimi.
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- EditorForm'a dokunmadan çalışıyor mu? Kapanışta arka plan işi iptal/dispose?
- screen_*.png'lere bak: ses izi iki temada okunur mu; video izi kare kare mi.
- Dikey videoda şerit oranı doğru mu.

---

## WORKER RAPORU

### Değişen dosyalar
- `MyProject.Video\MediaStrips.cs` (YENİ): `ThumbnailStrip`, `Waveform`, `MediaStrips.ExtractThumbnails / ExtractWaveform`,
  `CacheDirectory` (varsayılan `MediaImporter.CacheDirectory`; testler kendi %TEMP% klasörünü verir), `StripCachePath / WaveformCachePath`.
  Önbellek: `<anahtar>.strip48.bin`, `<anahtar>.wave100.bin`. Başlıkta sihirli sayı + biçim sürümü + boyutlar, dosya boyu tam tutmalı;
  tutmuyorsa yok sayılıp yeniden üretilir. Önce `.part` dosyasına yazılıp yerine taşınır. Anahtar = tam yol + boyut + değişme zamanı +
  tür + sürüm (SHA1, 16 hex). MediaImporter'a dokunulmadı.
- `MyProject.UI\Editor\Timeline\TimelineView.cs`: video izi 1.5 × LaneHeight (54 px) ve küçük resim şeridi; altında ses izi (RowHeight)
  ve dalga formu; arka plan yüklemesi; test için `VideoTrackBounds`, `AudioTrackBounds`, `StripsLoading`, `ThumbnailCount`,
  `WaveformBucketCount`, `StripsError`, `StripsLoaded` olayı. `MinimumSize` yeni izlere göre büyüdü.
- `tools\VideoSandbox\Program.cs` (ORTAK): yalnız 1 satır eklendi: `Step("G34. …", Step28MediaStrips)`.
- `tools\VideoSandbox\Program.MediaStrips.cs` (YENİ, partial): G34 adımının gövdesi. Ortak dosyaya az dokunmak için ayrı dosyaya kondu.
- `tools\TimelineSandbox\Program.cs`: Test16Strips, `World.SetRealMedia`, şerit videosu üreticisi; Test12 artık gerçek video kullanıyor
  (timeline*.png'lerde şerit görünsün diye).
- `tools\TimelineSandbox\TimelineSandbox.csproj`: `tools\Shared\ScreenCapture.cs` Link ile eklendi.

### Tasarım notları
- **Arka plan:** `EnsureStrips()` (Attach / RefreshFromDocument / OnHandleCreated) `doc.Media.Path` değişince eski
  `CancellationTokenSource`'u iptal eder (ffmpeg ölür) ve istek numarasını artırır. `Task.Run` ffmpeg/önbellek → Bitmap işini yapar;
  sonuç `BeginInvoke` ile UI'ya gelir. İstek numarası eskiyse Bitmap'ler atılır: son istek kazanır.
  Dosya yoksa (testlerdeki `C:\sahte\video.mp4`) yükleme başlatılmaz.
- **OnPaint'te ayırma yok:** byte[] → Bitmap çevrimi (LockBits + Marshal.Copy) ve iz yüksekliğine ölçekleme (48 → 50 px) yüklemede,
  arka planda **bir kez** yapılır; `List<Bitmap>` alanda saklanır. OnPaint yalnız ölçeklenmemiş `DrawImage` ile çizer.
  Medya değişince ya da Dispose'da Bitmap'ler bırakılır. (Kalem/fırça ayırmaları mevcut çizim koduyla aynı düzeyde.)
  Ölçüm: şerit + dalga yüklüyken tam çizim ortalama 2.7 ms.
- **Kare seçimi:** döşemeler 0 anından kesintisiz dizilir; her döşemeye `round(ortanın ms'i / 500)` numaralı kare konur
  (yakınlaşınca aynı kare tekrarlanır, uzaklaşınca kareler atlanır).
- **Dalga:** her piksel sütununa düşen kova aralığının en büyük tepesi; ortadan simetrik dikey çizgi. Renk:
  `UiTheme.Blend(Accent, TimelineRuler, 0.2)`. Ses yoksa "ses yok", yüklenirken "ses dalga formu hazırlanıyor…" yazar;
  video izinde "küçük resimler hazırlanıyor…" çıkar.
- İsabet testi: efekt satırları `FooterTop`'a kadar sürer. İzlere tıklayınca kafa oraya gider (seçim olmaz). Eski sürükle, bırak,
  yapış ve yakınlaştır testleri değişmeden geçiyor.

### Kontroller
- ✅ check.ps1 çıkış 0: `SONUC: TUM KONTROLLER GECTI (13 sandbox)`. Bu koşuda yalnız G31 paralel çalışıyordu.
  (Dünkü paralel koşuda EditorUi/Effects/Render/ShaderUi başkalarının yarım işi yüzünden kalmıştı; bugün hepsi geçti.)
- ✅ VideoSandbox G34 adımı:
  - Şerit 8 kare, 86x48. 85±1 bekleniyordu, çift sayıya yuvarlandı.
  - Dalga 402 kova; tepe ortalaması 0.509.
  - Sessiz videoda boş dalga, hata yok.
  - Dikey video genişliği 28 (27±1).
  - İkinci çağrı önbellekten 0.9 ms; bozuk önbellek yeniden üretildi; iptal OperationCanceledException veriyor.
- ✅ **Hız:** 60 sn 1080p (`-g 15`) videoda şerit 1002 ms (120 kare) + dalga 122 ms (6001 kova) = **1124 ms** (hedef ≤ 4000).
  Bu ölçüm yalnız `VFX_PERF_STRICT=1` ya da `VFX_STRIPS_PERF=1` iken çalışır, çünkü videoyu üretmek check.ps1'i uzatır.
  Strict modda kapıdır.
- ✅ TimelineSandbox 79/79:
  - setMedia 0 ms'de döndü; yükleme arka planda.
  - Görüntü: 34 farklı döşeme rengi; ses izinde 577/1000 sütunda dalga.
  - Yakınlaştırmadan sonra yeniden çizildi; uzaklaşınca da iz dolu.
  - Sürükleme ve tıklamalar doğru; sessiz ya da var olmayan videoya geçişte de doğru.
- ✅ PNG'ler (`%TEMP%\TimelineSandbox\`): `timeline.png`, `timeline_light.png`, `editor_timeline.png`,
  `timeline_strips_dark.png`, `timeline_strips_light.png`, `screen_timeline_dark.png`, `screen_timeline_light.png`.
  Bu oturumda CopyFromScreen pencereyi yakalayamadı; screen_*.png'ler ScreenCapture'ın PrintWindow yedeğiyle alındı.
  ScreenCapture tamamen hata verirse test KALDI saymaz, BİLGİ yazar.

### git status --short (benim dosyalarım)
```
 M MyProject.UI/Editor/Timeline/TimelineView.cs
 M tools/TimelineSandbox/Program.cs
 M tools/TimelineSandbox/TimelineSandbox.csproj
 M tools/VideoSandbox/Program.cs        (yalnız 1 Step satırı; G32'nin satırı da bu dosyada)
?? MyProject.Video/MediaStrips.cs
?? tools/VideoSandbox/Program.MediaStrips.cs
```

### Sorunlar / tahminler
- Video izi 1.5× ve yeni ses izi alttan 54 px yer alıyor. EditorForm zaman çizgisini `RowHeight * 8` (224 px) yükseklikte tutuyor;
  görünür efekt satırı ~3.6'dan ~2.1'e indi (dikey kaydırma çubuğu çıkıyor).
- Şerit ve dalga aynı arka plan görevinde sırayla üretiliyor (ilk açılışta ~1.1 sn / 60 sn video). Önbellekten anında geliyor.
- Dün paralel koşudayken UI derlemesi bir süre G26'nın yarım EditorForm'u yüzünden kırıldı; bekleyince düzeldi.

### BM'den istekler
- EditorForm (G26): zaman çizgisi yüksekliği `UiTheme.RowHeight * 10` (280 px) olsun ki yeni izlerle yine ~3.5 efekt satırı görünsün.

### Ne öğrendik?
- Dalga formunda kova başına **tepe** (en büyük |örnek|) alınır, ortalama değil. Sinüs gibi iner çıkar sesin ortalaması sıfıra yakındır.
  Davul vuruşu ya da alkış gibi kısa, sivri bir ses de ortalamada çevresindeki sessizlikle karışıp kaybolur. Tepe ise vuruşu tam
  gösterir; efekti vuruşa oturtmak için gereken de budur.
- Bir piksel sütunu en iyi yakınlaştırmada bile ~1 ms'dir; 100 kova/sn ise 10 ms çözünürlük demek. 8000 Hz örnekleme 4000 Hz'e kadar
  frekansı taşır (Nyquist) ve 10 ms'lik kovada 80 örnek eder. Bu, sesin ne zaman yükselip düştüğünü (zarfını) görmeye fazlasıyla yeter.
  48 kHz okumak işi 6 kat büyütür ama ekranda fark yaratmaz.
- Yakınlaştırmada döşemeler hep 0 anından dizilir. Her döşemeye, **ortasının zamanına en yakın** kare konur. Yakınlaşınca bir döşeme
  500 ms'den kısa sürer ve aynı kare tekrar eder; uzaklaşınca uzun sürer ve aradaki kareler atlanır. Böylece şerit hiç boşluksuz kalır
  ve her resim altındaki ana denk gelir.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay. screen_timeline_dark/light.png'ye bakıldı: şerit kare kare, dalga formu iki temada okunur. 60 sn 1080p ilk üretim 1124 ms (hedef ≤ 4000). OnPaint'te Bitmap ayırma yok (arka planda bir kez). Açık: gerçek uzun klipte ve telefon (dikey) videosunda elle bak.
