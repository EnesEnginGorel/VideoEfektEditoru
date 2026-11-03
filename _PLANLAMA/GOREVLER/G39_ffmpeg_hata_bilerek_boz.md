# G39 · ffmpeg hata denetimi (EKSİKLER A2, P0) + sandbox'lara bilerek-boz kontrolleri

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga A (G37 ‖ G38 ‖ G39), K-033 |
| Bağımlılık | commit 6b93827 |
| Boyut | orta |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Ortak kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu dosyanın en altındaki "WORKER RAPORU"nu yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi baştan sona oku (kod kuralları, katmanlar, tuzaklar, test düzeni). Bu promptla çelişirse bu prompt geçerlidir.
- AYNI ANDA 2 worker daha aynı klasörde çalışıyor (Dalga A: G37 ProjectDocument v2, G38 arayüz kiti, G39 ffmpeg hata denetimi + bilerek-boz).
  Dosya sahipliği aşağıdaki tabloda. Başkasının dosyasına DOKUNMA. "Ortak" dosyalarda yalnız EKLE (başkasının satırını değiştirme/silme) ve her
  düzenlemeden HEMEN ÖNCE dosyayı yeniden oku.
- Derleme başka worker'ın yarım değişikliği yüzünden kırılırsa (hata senin dosyanda değilse): 2–3 dk bekle, yeniden dene; onu düzeltmeye kalkma, raporda yaz.
  Kendi projeni ayrı derleyebilirsin: `dotnet build <proje.csproj>`.
- check.ps1'i yalnız işin sonunda çalıştır. Paralel koşular ortak %TEMP% klasörleri ve aynı anda ffmpeg yüzünden sahte KALDI verebilir: KALDI görürsen
  ilgili sandbox'ı tek başına yeniden çalıştır (`dotnet run --project tools\<Ad>Sandbox --no-build`) ve raporda belirt. Hız uyarıları (strict değil) kapı değildir.
- MyProject.UI.exe açıksa KAPATMA (öğrencinin olabilir); derleme kilitlenirse `-p:OutDir=<scratch>` ile derle ve raporda yaz.
- git commit ATMA. git stash / checkout / reset / clean / restore YAPMA (başkalarının yarım işi silinir). Ağaçta commit dışı `MyProject.Effects\Glsl\` ve
  `tools\ShaderUiSandbox\GlslSamples.cs` var (rafta bir görev): dokunma, silme.
- **Bilerek-boz kuralı (yeni, hepsine):** yazdığın her yeni kontrol grubunda en az bir "bilerek-boz" kontrolü olsun: bilinen KÖTÜ girdi kontrolden
  DÜŞMELİ (ör. bozuk dosya → hata bekleniyor), bilinen İYİ girdi GEÇMELİ. Böylece kontrolün gerçekten bir şey yakaladığı kanıtlanır.
  Çıktıda adı "bilerek-boz:" ile başlasın.

## Dosya sahipliği (Dalga A)
| Görev | Yalnız o yazar |
|---|---|
| G37 ProjectDocument v2 | MyProject.Engine\ kökündeki dosyalar (ProjectDocument*.cs, ProjectMigrations.cs, ProjectFile.cs, ProjectDescriber.cs, EditorSession.cs, Suggest.cs, TimeMap.cs, yeni Animatable/Timeline dosyaları — yeni dosyalar için `MyProject.Engine\Model\` klasörü kullanılabilir), MyProject.Engine\Commands\, tools\EngineSandbox, docs\PROJE_BICIMI.md (yeni) |
| G38 Arayüz kiti | MyProject.UI\Controls\ (yeni dosyalar + mevcut kit dosyaları), MyProject.UI\Editor\ItemInspector.cs, MyProject.UI\Editor\TransportBar.cs, MyProject.UI\Editor\EditorForm.cs (yalnız bağlantı), MyProject.UI\Editor\FullscreenPreviewForm.cs, MyProject.UI\Presets\ParamPanel.cs, tools\EditorUiSandbox, tools\PresetUiSandbox, docs\TASARIM.md (yalnız yeni kontrollerin bölümü) |
| G39 ffmpeg hata denetimi + bilerek-boz | MyProject.Video\ (AudioOutput.cs hariç), MyProject.Engine\Render\, MyProject.Engine\Preview\PreviewAudio.cs, tools\vfxcli\, tools\VideoSandbox, tools\RenderSandbox, tools\EffectsSandbox, tools\LibrarySandbox, tools\TimelineSandbox, tools\ExportUiSandbox |
| **Ortak (yalnız ekle, hemen önce yeniden oku)** | MyProject.Engine\EngineError.cs (yeni hata kodu sabitleri), MyProject.UI\UiTheme.cs (yeni belirteç), tools\McpSandbox\Program.cs (yalnız komut sayısı gibi sabitlerin güncellenmesi gerekirse) |
- Burada adı geçmeyen dosyaya (README.md, CLAUDE.md, check.ps1, Database\, BLL/DAL, MyProject.Effects\, hocanın/öğrencinin giriş formları, PreviewPlayer.cs …) DOKUNMA;
  gerekirse raporda "BM'den istek" olarak yaz.
- G37 aynı anda ProjectDocument'ı şema 2'ye çıkarıyor; `doc.Media`, `EffectsTrack`, EffectItem özellikleri uyumluluk için AYNI kalacak. Render\ dosyalarında
  bunları kullanmaya devam et; model değişikliğine uyum SENİN işin değil.

## Görev
### 1) A2: ffmpeg'in kod çözme hatası "başarılı bitiş" sayılıyor
Bugün `RenderService.Export` döngüsü `if (!reader.ReadFrame(inBuf)) break;` ile biter ve FrameReader'ın ffmpeg sürecinin çıkış kodunu HİÇ denetlemez:
ffmpeg yarıda ölürse ya da dosya bozuksa yarım video "Tamamlandı" diye kaydedilir. FrameWriter çıkış kodunu denetliyor (FrameWriter.cs ~127); okuyucu denetlemiyor.
- Önce ÖLÇ (tahmin etme): sandbox'ın ürettiği test videosundan üç bozuk kopya üret ve her birinde ffmpeg'in çıkış kodunu, stderr'ini ve okunan kare sayısını kaydet:
  (a) dosyanın %60'ında kesilmiş (faststart'lı mp4, moov başta), (b) ortasında 64 KB sıfırlanmış, (c) okuma sırasında ffmpeg süreci öldürülmüş (FrameReader.ProcessId).
  Sonuçları rapora tablo olarak yaz. ffmpeg bazı bozulmaları gizleyip 0 ile çıkabilir: bu yüzden çıkış kodu TEK BAŞINA yetmeyebilir.
- Kural (ölçüm sonucu farklı bir şey gösterirse raporda gerekçeyle öner, uygula): akış bitince FrameReader süreci bekler ve sonucu açıklar
  (`ExitCode`, `CompletedNormally`, `FramesRead`, stderr özeti). Dışa aktarma şu durumlarda BAŞARISIZ: çıkış kodu ≠ 0, ya da okunan kare sayısı beklenen kare sayısından
  (TimeMap ile süre → kare) 2'den fazla az. stderr'de kod çözme hatası olup kareler tam ise: başarılı ama UYARI (ExportResult.Warnings).
  Başarısızlıkta yarım dosya silinir (iptaldeki gibi), hata Türkçe ve makinece okunur: ne oldu + ffmpeg'in son 3 stderr satırı + ipucu ("video dosyası bozuk olabilir;
  yeniden içe aktarmayı deneyin"). Yeni hata kodu gerekiyorsa EngineError.cs'e EKLE (ortak dosya).
- Aynı denetimi diğer ffmpeg okuyan yollara uygula ve hangi yolu nasıl düzelttiğini raporda listele: RenderService.RenderFrame, ThumbnailRenderer, MediaStrips,
  SceneDetector, AudioReader, MediaImporter (çalışma kopyası üretimi: bozuk girdide anlaşılır hata, yarım çalışma kopyası önbellekte KALMAMALI — sonraki açılışta
  yarım dosya "hazır" sanılırsa felaket), GifEncoder, PreviewAudio. PreviewPlayer.cs senin değil: önizlemede okuyucu hatası nasıl görünüyor, yalnız gözlemle ve raporda yaz.
- vfxcli: başarısız render/export çıkış kodu ≠ 0 ve stderr'e hata JSON'u (docs\VFXCLI.md'deki hata biçimi).
- Dışa aktarma diyaloğu (MyProject.UI\Export\ — dosyası senin DEĞİL): ExportResult'taki hata/uyarı zaten gösteriliyorsa yeter; gösterilmiyorsa raporda BM'den istek yaz.
  ExportUiSandbox'ta (senin) başarısız dışa aktarmanın "Tamamlandı" göstermediğini test et.

### 2) Bilerek-boz kontrolleri (VFX Factory'nin yöntemi: kontrolün kendisini de sına)
Sahip olduğun her sandbox'a en az bir bilerek-boz kontrolü ekle; mevcut kontrollerin hangilerinin zaten "kötü girdi reddediliyor mu" sınadığını raporda kısaca listele.
Öneriler (uygunsuzsa daha iyisini seç):
- VideoSandbox: bozuk/kesik dosya → FrameReader/MediaImporter hata veriyor; sağlam dosya geçiyor.
- RenderSandbox: (a)(b)(c) bozulmalarında Export başarısız ve çıktı dosyası yok; sağlamda başarılı.
- EffectsSandbox: altın kare karşılaştırıcısı, parametresi bilerek değiştirilmiş bir render'ı (ör. shake genliği +1 px) YAKALAMALI; sözdizimi hatalı bir SkSL derlenmemeli ve
  hata satırı doğru olmalı. (Altın PNG'leri GÜNCELLEME; yalnız karşılaştırıcıyı sına.)
- LibrarySandbox: başka kullanıcının kaydına erişim reddediliyor; geçersiz preset JSON'u reddediliyor (zaten varsa listele, yoksa ekle).
- TimelineSandbox, ExportUiSandbox: birer anlamlı bilerek-boz.
- Çıktıda "bilerek-boz:" önekli satırlar; sandbox sonunda kaç bilerek-boz kontrolü koştuğu yazılsın.

## Okunacak dosyalar
- MyProject.Video\FrameReader.cs, FfmpegProcess.cs, FrameWriter.cs, MediaImporter.cs, MediaStrips.cs, SceneDetector.cs, AudioReader.cs, GifEncoder.cs
- MyProject.Engine\Render\RenderService.cs, ThumbnailRenderer.cs, MyProject.Engine\Preview\PreviewAudio.cs, MyProject.Engine\EngineError.cs
- tools\vfxcli\, docs\VFXCLI.md; sahip olduğun sandbox'ların Program.cs'leri (kalıp)

## Bitti sayılır
- [ ] Ölçüm tablosu (a)(b)(c): çıkış kodu, stderr özeti, okunan/beklenen kare
- [ ] Export bozuk girdide BAŞARISIZ + yarım dosya silinmiş + anlaşılır hata; sağlam girdide çıktı ve altın kareler DEĞİŞMEDİ
- [ ] Diğer ffmpeg yolları denetlendi (liste raporda); bozuk girdide yarım çalışma kopyası önbellekte kalmıyor
- [ ] vfxcli hata çıkış kodu
- [ ] Sahip olduğun her sandbox'ta en az bir bilerek-boz
- [ ] check.ps1 çıkış 0 (paralel koşu sahte KALDI verebilir: tek başına yeniden koş)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, ✅/❌, ölçüm tablosu, check.ps1 özeti, `git status --short`, sorunlar, tahminler,
BM'den istekler (CLAUDE.md'ye eklenmesi gereken tuzak adayı varsa tek satırla yaz); öğrenciye 3–6 cümle "Ne öğrendik?"
(neden çıkış kodu tek başına yetmez; bilerek-boz kontrol neden "testin testi"dir).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Ölçüm gerçek mi (üç bozulma, sayılar)? Kare sayısı toleransı VFR/son kare yuvarlamasında sahte hata üretmiyor mu (öğrencinin WhatsApp klibi, 29.97)?
- MediaImporter yarım çalışma kopyası: atomik yazım (.tmp → rename) mı?
- Yeni tuzak varsa CLAUDE.md'ye BM aynı gün ekler (K-033).

---

## WORKER RAPORU
**Devam oturumu (Sonnet, 2026-11-03):** önceki worker'ın kodu prompta göre gözden geçirildi, değişiklik gerekmedi; ölçümler yeniden alındı; temiz `check.ps1` koşuldu.

**check.ps1: çıkış 0 — "TUM KONTROLLER GECTI (13 sandbox)"**, başka worker çalışmıyordu, sahte KALDI yok. Hız UYARI'ları strict değil (zoomblur 195 ms, motionblur 185 ms vb. HeavyByDesign/uyarı bandı). Bilerek-boz sayıları: VideoSandbox 24, RenderSandbox 11, EffectsSandbox 4, LibrarySandbox 5, TimelineSandbox 3, ExportUiSandbox 3.

### Ölçüm tablosu (yeniden ölçüldü; sandbox çıktısından)
VideoSandbox — FrameReader doğrudan (854x480, beklenen 150 kare):
| durum | ffmpeg çıkış kodu | okunan/beklenen | stderr satırı | karar |
|---|---|---|---|---|
| sağlam | 0 | 150/150 | 0 | tamam |
| (a) %60 kesik (faststart) | **0** | 88/150 | 6 (`Invalid NAL unit size`, `Error splitting the input into NAL units`, `Decoding error`) | BAŞARISIZ (kare eksik) |
| (b) ortada 64 KB sıfır | **0** | 150/150 | 30 (`co located POCs unavailable`, `Error submitting packet to decoder`) | UYARI (kareler tam) |
| (c) okurken süreç öldürüldü | -1 | 30/150 | 0 | BAŞARISIZ |

RenderSandbox — `RenderService.Export` (360p, beklenen 120 kare):
| durum | Ok | kod | çıkış kodu | okunan/beklenen | çıktı dosyası |
|---|---|---|---|---|---|
| sağlam | True | – | 0 | 120/120 | var |
| (a) kesik | False | MEDIA_DECODE_FAILED | 0 | 72/120 | silindi |
| (b) sıfırlı | True | MEDIA_DECODE_WARNING (Warnings) | 0 | 120/120 | var |
| (c) öldürüldü | False | MEDIA_DECODE_FAILED | -1 | 81/120 | silindi, yetim ffmpeg yok |

Sonuç: prompttaki varsayım doğrulandı — (a) ve (b)'de ffmpeg **0 ile çıkıyor**; çıkış kodu tek başına yetmez. Kesiği kare sayısı, içi bozuğu stderr, öldürülmeyi çıkış kodu yakalar. Kural promptla aynı uygulandı (kod≠0 ya da >2 kare eksik = başarısız; kareler tam + stderr hata = uyarı).

### Yapılanlar (✅)
- ✅ `FrameReader.Finish(expected)` → `FrameReadOutcome` (ExitCode, CompletedNormally, FramesRead, ExpectedFrames, MissingFrames, StderrTail, Failed/HasWarning, Describe, Hint); boru kopması IOException akış sonu sayılır; akış bitmeden Finish → InvalidOperationException (WaitForExit kilidi yok). Yeni dosya `MyProject.Video\FrameReadOutcome.cs`.
- ✅ `EngineError.cs` (ortak, yalnız ekleme): `MediaDecodeFailed`, `MediaDecodeWarning` (G37'nin Overlap/UnknownPath satırları dokunulmadan duruyor).
- ✅ Export: bitişte `Finish`; başarısızsa `writer.Finish` çağrılmaz, Dispose yarım mp4'ü siler; hata = ne oldu + kare sayısı + ffmpeg son 3 satır + ipucu ("video dosyası bozuk ya da kesik olabilir; videoyu yeniden içe aktarmayı deneyin"). `ExportResult.Warnings`, `ReadOutcome` eklendi.
- ✅ Diğer ffmpeg yolları:
  - `RenderFrame`/`RenderFrameToPng`: kare okunamayınca Finish; hata ya da belgedeki sürenin son 3 karesinden önceyse MEDIA_DECODE_FAILED, yoksa eski RenderFailed. ÖLÇÜM: kesik dosyada kopuk bölgeye `-ss` ile atlayınca ffmpeg hiç hata yazmadan 0 çıkıyor, bu yüzden süre-karşılaştırması gerekti.
  - `ThumbnailRenderer`: aynı mantık (8 satır).
  - `MediaImporter`: çalışma kopyası `.part`'a yazılır, kare sayısı doğrulanır (±2), sonra taşınır, EN SON sidecar → atomik; kesik kaynakta InvalidDataException + SourceHint, önbellekte `.part`/kopya/sidecar kalmıyor (testli). Ek: sidecar'a `workingSizeBytes`; sonradan kesilmiş kopya "hazır" sayılmaz, yeniden üretilir (testli). Kare tam ama stderr hatalıysa `ImportResult.Warnings`.
  - `MediaStrips`: eksik kare/ses → InvalidDataException, kısa şerit/dalga önbelleğe YAZILMAZ (testli).
  - `SceneDetector`: sonuca `Warnings` (bozuk/kesik videoda kesmeler eksik olabilir).
  - `AudioReader`: `FinishProblem()` (kesik dosyada `partial file` yakalanıyor).
  - `GifEncoder`: kesik girdide InvalidDataException, `.part`/yarım GIF silinir.
  - `PreviewAudio`: akış kendiliğinden bitince `FinishProblem` → `Problem` olayı + `LastProblem` (besleyici iş parçacığında tetiklenir).
- ✅ vfxcli: render/import/GIF hatasında çıkış 1 + stderr'e tek satır hata JSON'u (`{"ok":false,"errors":[…]}`, stdout biçimi korundu); `UYARI:` satırları; `TryImport`, `WriteErrorJsonToStderr`. docs\VFXCLI.md'ye DOKUNULMADI (dosya listemde yok) → BM isteği aşağıda.
- ✅ Bilerek-boz kontrolleri — her sahip olunan sandbox'ta. Zaten "kötü girdi reddediliyor mu" sınayanlar: LibrarySandbox'ta başka kullanıcının preset'ine erişim reddi ve geçersiz preset JSON'u (iyi/kötü çifti G39'da tamamlandı), TimelineSandbox ValueAt/setKeyframe geçersiz yol, EngineSandbox (G37) geçersiz belge kontrolleri. Yeni: EffectsSandbox — değişmemiş shake altın kareden %100 GEÇER, genlik 12→13 px %92,25 ile YAKALANIR (altın PNG'ler güncellenmedi), sözdizimi hatalı SkSL derlenmez ve hata satırı 21 doğru; ExportUiSandbox — kesik kaynakla StatusText "Bitti" DEMİYOR, sağlamda diyor; Render/Video/Timeline yukarıdaki gibi.

### Gözlem: PreviewPlayer (benim değil, dokunulmadı)
`PreviewPlayer.cs:601` `ReadFrame` false olunca `HandleReadFailure` çalışır: okuyucuyu kapatır, oynatmayı durdurur; kare sayısı sonuna 3 kareden yakınsa "süre fazla çıkmış" sayıp hata göstermez, değilse `_reader.LastError` ile hata verir. `Finish` kullanmıyor: ffmpeg hata yazmadan 0 ile biten kesik dosyada (LastError boş) önizleme sessizce erken durabilir; ses tarafı ise `PreviewAudio.Problem` ile bildirilebilir ama kimse dinlemiyor.

### Sorunlar / uyarılar
- Önizleme (PreviewPlayer) kesik dosyayı hâlâ tam yakalamıyor (yukarıda) — dışa aktarma ve içe aktarma yakalıyor.
- Kare toleransı 2 kare; 29.97/VFR WhatsApp klibiyle gerçek-dosya testi yapılmadı (sandbox 30 fps üretilmiş video). Sahte hata riski düşük (CFR'ye fps filtresiyle çevriliyor, Validate ±2) ama gerçek telefon klibi BM'nin elle denemesi önerilir.
- Ağaçtaki `MyProject.Effects\Glsl\` ve `tools\ShaderUiSandbox\GlslSamples.cs` dokunulmadan duruyor. G37'nin RenderSandbox T08/~607 ve ExportUiSandbox ~510 şema 2 satırlarına dokunulmadı; KALDI görmedim.

### BM'den istekler
1. `MyProject.UI\Export\ExportDialog.cs` `ExportResult.Warnings`'i HİÇ göstermiyor (yalnız Errors). Kare tam ama kaynakta kod çözme hatası varken kullanıcı uyarıyı göremez: dialoğa uyarı satırı eklenmeli.
2. `PreviewPlayer.HandleReadFailure` içinde `_reader.Finish()` çağrılıp sonuç gösterilmeli; `PreviewAudio.Problem` olayı arayüze bağlanmalı.
3. `docs\VFXCLI.md`: hata biçimi güncellemesi (stderr JSON, çıkış 1, `warnings`, MEDIA_DECODE_FAILED/WARNING).
4. CLAUDE.md tuzak adayı: "ffmpeg kesik/bozuk dosyada çoğu zaman 0 ile çıkar: çıkış kodu tek başına yetmez; kare sayısı + stderr'e de bak (`FrameReader.Finish`)."

### `git status --short` (özet)
57 satır `_PLANLAMA` hariç değişiklik/yeni dosya (G37+G38+G39 birlikte, commit yok). G39'a ait: `MyProject.Video\{AudioReader,FrameReader,GifEncoder,MediaImporter,MediaStrips,SceneDetector,VideoInfo}.cs`, yeni `MyProject.Video\FrameReadOutcome.cs`, `MyProject.Engine\Render\{RenderService,ThumbnailRenderer}.cs`, `MyProject.Engine\Preview\PreviewAudio.cs`, `MyProject.Engine\EngineError.cs` (ortak), `tools\vfxcli\Program.cs`, `tools\{Effects,ExportUi,Render,Timeline,Video}Sandbox\Program.G39.cs` (yeni) + Program.cs'ler, `tools\LibrarySandbox\Program.cs`.

### Ne öğrendik?
Bir programın "çıkış kodu 0" demesi işin doğru bittiği anlamına gelmez: ffmpeg kesik dosyayı "dosyanın sonuna geldim" sanıp 0 ile çıkıyor, içi bozuk dosyada ise boşlukları tekrar karelerle doldurup yalnız stderr'e not düşüyor. Bu yüzden üç kanıta birden baktık: çıkış kodu, kare sayısı, stderr. Bilerek-boz kontrol "testin testi"dir: kontrol hiçbir zaman başarısız olmuyorsa ya hatayı yakalıyordur ya da hiçbir şeye bakmıyordur, bunu ayırt etmenin yolu bilinen kötü girdiyi verip gerçekten düşmesini görmektir (ör. shake genliği +1 px altın karede yakalandı).

### DEVAM NOTU (BM, 2026-10-30): ilk worker (Opus) oturum sınırında durdu, kod bitmiş görünüyor
Git'e bakıp ağaçtaki işin üstüne devam et; hiçbir şeyi geri alma (git stash/checkout/reset YOK).
- **Ağaçta var:** `MyProject.Video\FrameReadOutcome.cs`, FrameReader, AudioReader, GifEncoder, MediaImporter, MediaStrips, SceneDetector, VideoInfo; `Engine\Render\RenderService.cs`, ThumbnailRenderer, `Preview\PreviewAudio.cs`; vfxcli; `tools\*\Program.G39.cs` (Effects, ExportUi, Render, Timeline, Video), LibrarySandbox. Worker "uygulama bitti, diff doğru" dedi; BM henüz doğrulamadı.
- **Yapılmadı:** temiz check.ps1 (derleme G37'nin yarım `tools\EngineSandbox`'ında kaldı, `T21…T28`: bu senin hatan değil, düzeltme), bu rapor. Promptun istediği ölçüm tablosu (a)(b)(c) worker'ın oturumunda kaldı: sayılar elinde yoksa yeniden ölç.
- **`tools\RenderSandbox\Program.cs` T08 + ~607 ve `tools\ExportUiSandbox\Program.cs` ~510 satırları G37'nin:** şema 2 yüzünden `tracks[0]`/`media.sourcePath` kaynaklı KALDI görürsen G37 bitmemiştir, sen düzeltme, raporda yaz.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay (BM, 2026-11-03; commit bekliyor). Strict check tek başına 13 sandbox GEÇTİ; VideoSandbox 24 bilerek-boz. Ölçüm ikna edici: kesik ve içi bozuk dosyada ffmpeg 0 ile çıkıyor → kare sayısı + stderr + çıkış kodu birlikte. MediaImporter atomik (.part + doğrulama + sidecar en son). Tuzak CLAUDE.md'ye eklendi. Açık kalan (worker'ın BM istekleri, G39-b adayı): ExportDialog Warnings'i göstermiyor; PreviewPlayer.HandleReadFailure Finish kullanmıyor + PreviewAudio.Problem arayüze bağlı değil; docs\VFXCLI.md hata biçimi. Öğrencinin 29.97/VFR telefon klibiyle elle deneme önerilir.
