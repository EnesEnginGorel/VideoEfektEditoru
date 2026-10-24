# G32 · Sahne kesmesi algılama + GIF dışa aktarma (vfxcli)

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
Sen G32'sin. Sonra oku: C:\Proje\docs\VFXCLI.md, C:\Proje\tools\vfxcli\Program.cs, C:\Proje\MyProject.Video\FfmpegProcess.cs, FrameReader.cs,
MediaImporter.cs (ffmpeg süreç kalıbı: Job Object, asenkron stderr, iptal), tools\RenderSandbox\Program.cs (vfxcli testleri burada).

## Görev
### 1) Sahne kesmesi (MyProject.Video\SceneDetector.cs, yeni; Video efekt/Skia bilmez)
Videodaki kesme anlarını bul ki kullanıcı (ya da LLM) her kesmeye bir "Darbe" efekti/paketi koyabilsin.
- `SceneDetectResult Detect(string path, double threshold = 0.4, IProgress<double> progress = null, CancellationToken ct = default)`.
  ffmpeg: `-hide_banner -i <yol> -an -vf "scale=320:-2,select='gt(scene,THR)',showinfo" -f null -` ; stderr ASENKRON okunur (BeginErrorReadLine — CLAUDE.md tuzağı),
  `showinfo` satırlarından `pts_time:` ayrıştır (InvariantCulture). scale=320 → hız. Sonuç: List<SceneCut> { long AtMs; double Score } (score: `scene` değeri —
  showinfo'da yoksa yalnız AtMs, Score = NaN; nasıl aldığını raporda yaz) + çalışma süresi.
- Yakın kesmeleri birleştir: iki kesme arası < 300 ms ise ilkini tut. Eşik 0.05–0.95 dışı → ArgumentException, Türkçe, geçerli aralıkla.
- FfmpegProcess / Job Object / PowerThrottling kalıbını kullan (yetim ffmpeg kalmasın, iptalde süreç ölür).

### 2) GIF (MyProject.Video\GifEncoder.cs, yeni)
- `Encode(string inputMp4, string outGif, int fps = 15, int width = 480, IProgress<double>, CancellationToken)`: iki geçişli palet
  (`palettegen=stats_mode=diff` → `paletteuse=dither=bayer:bayer_scale=3`), %TEMP%'te palet; iptalde yarım dosya silinir. fps 5–30, width 120–1080 dışı → açık hata.

### 3) vfxcli (sen sahibisin) — yeni alt komutlar, mevcutlar DEĞİŞMEZ
- `scenes <video|proje.vfxproj> [--threshold 0.4] [--json]` → kesmeleri yazar (JSON: [{atMs, score}]).
- `scenes <proje.vfxproj> --add-markers [--label kesme]` → her kesmeye addMarker (tek Batch = atomik) + atomik kayıt.
- `scenes <proje.vfxproj> --place <efektKodu> [--offset-ms -40]` → her kesmeye addEffect (Batch), offset ile (darbenin tepesi kesmeye denk gelsin diye varsayılan
  −40 ms; 0'ın altına düşen başlangıç 0'a kıstırılır). Mevcut komut sözleşmesini kullan (EditorSession.ExecuteBatch), yeni Engine komutu YAZMA (Engine G26'nın).
- `render <proje> --out x.gif [--fps 15] [--width 480]`: çıktı uzantısı .gif ise önce geçici mp4 (sessiz), sonra GifEncoder; geçici dosya silinir.
- Help tablosu ve Commands dizisi güncellenir; hatalar mevcut vfxcli kalıbında (JSON, çıkış kodu).
- docs\VFXCLI.md: yeni alt komutlar, örnek oturum ("klipteki her kesmeye flash koy").

### 4) Testler (tools\RenderSandbox — sen sahibisin; tools\VideoSandbox\Program.cs ORTAK: yalnız ekle)
- VideoSandbox (kendi Step'in): lavfi ile 3 parçalı test videosu üret (her biri 1 sn, farklı içerik: testsrc2 / smptebars / renkli düz `color=c=red`), concat
  → Detect: 2 kesme, 1000 ± 40 ms ve 2000 ± 40 ms; düz tek sahne videoda 0 kesme; eşik 1.2 → açık hata; iptal 100 ms içinde ffmpeg'i öldürüyor (süreç listesi).
  GifEncoder: 2 sn → GIF var, ffprobe ile genişlik 480, kare sayısı 30 ± 2.
- RenderSandbox: `vfxcli scenes` JSON, `--add-markers` (2 işaret, tek geri alma = tek Batch), `--place flash` (2 öğe, startMs = kesme−40), `render --out .gif`.
- 60 sn 1080p videoda Detect süresini ölç ve raporla (hedef ≤ 6 sn; video üret: `ffmpeg -f lavfi -i testsrc2=size=1920x1080:rate=30 -t 60 -c:v libx264 -g 15
  -pix_fmt yuv420p`; %TEMP%'e).

## Bitti sayılır
- [ ] check.ps1 çıkış 0 (paralel sahte KALDI'ları ayır)
- [ ] Yukarıdaki VideoSandbox ve RenderSandbox kontrolleri GEÇTİ; 60 sn 1080p Detect süresi raporda
- [ ] Mevcut vfxcli komutlarının çıktısı değişmedi (RenderSandbox'ın eski kontrolleri geçiyor)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur (değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, sorunlar, tahminler, BM'den istekler) ve
öğrenciye 3–6 cümle "Ne öğrendik?": ffmpeg `scene` puanı neyi ölçer (ardışık karelerin farkı), eşik neden 0.4; GIF neden palet ister (256 renk).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- stderr asenkron mı? İptalde süreç gerçekten ölüyor mu? Score ayrıştırması güvenilir mi?
- Editöre "Sahne kesmelerini işaretle" düğmesi M2-2'de (EditorForm G26'nın) — BM'nin notu.

---

## WORKER RAPORU

**Durum:** ✅ bitti (benim kontrollerim tümü GEÇTİ). check.ps1 çıkışı 1, ama nedeni paralel worker'lar (aşağıda).

### Değişen dosyalar
- `MyProject.Video\SceneDetector.cs` (yeni): `Detect(path, threshold=0.4, progress, ct)` → `SceneDetectResult { Cuts: List<SceneCut{AtMs, Score}>, Threshold, Elapsed }`;
  `Merge` (< 300 ms ise ilki kalır, internal), `MinThreshold/MaxThreshold` sabitleri, `LastProcessId` (internal, iptal testi için).
- `MyProject.Video\GifEncoder.cs` (yeni): `TimeSpan Encode(inputMp4, outGif, fps=15, width=480, progress, ct)`; iki geçiş (palettegen stats_mode=diff →
  paletteuse dither=bayer:bayer_scale=3), palet `%TEMP%\vfx_palette_<guid>.png` (her durumda silinir), çıktı önce `<out>.part`, başarıda taşınır; iptal/hatada .part silinir.
- `tools\vfxcli\Program.cs`: yeni `scenes` alt komutu (`--threshold`, `--json`, `--add-markers [--label]`, `--place <efekt> [--offset-ms]`, ikisi birlikte de olur),
  `render --out x.gif [--fps] [--width]` dalı (`CmdRenderGif`), Help + Commands dizisi, `ParseRange`, `ScaledProgress`. mp4 `render` yolu ve diğer komutlar DEĞİŞMEDİ
  (yalnız mp4'e `--fps/--width` verilirse artık çıkış 2: önceden de bilinmeyen seçenek = 2 idi).
- `tools\RenderSandbox\Program.cs`: `T18_CliScenesGif` (19 kontrol).
- `tools\VideoSandbox\Program.cs` (ortak, yalnız ekleme): `Step("G32. Sahne kesmesi + GIF", ...)` satırı (G34'ün satırından sonra) + `StepG32ScenesGif/StepG32Cancel/StepG32Gif`,
  yardımcılar `G32Ffprobe`, `G32Progress` (çakışmasın diye G32 önekli). 20 kontrol.
- `docs\VFXCLI.md`: tabloya 4 satır + "klipteki her kesmeye flash koy" örnek oturumu, score/eşik/offset/çıktı açıklaması.

### Bitti sayılır
- ✅ VideoSandbox G32 kontrolleri: 2 kesme 1000/2000 ms (puan 0.724/0.527), düz videoda 0, eşik 1.2 → ArgumentException (aralık mesajda), birleştirme,
  iptal → ffmpeg 0 ms'de öldü (`Process.GetProcessById(LastProcessId).HasExited`), OperationCanceledException; GIF 480 genişlik, 30 kare, fps/genişlik aralık hataları, iptalde dosya yok.
- ✅ RenderSandbox: `scenes --json` (video ve proje), `--add-markers` (2 işaret, revision 1, createdIds [mk_1, mk_2]; aynı `commands` taze oturumda tek Undo ile 0 işarete döner
  ve CanUndo=false), `--place flash` (960, 1960 = kesme−40), `--offset-ms -5000` → 0'a kıstırma, `--place flsh` → UNKNOWN_EFFECT hint 'flash' proje değişmedi,
  `render --out .gif --width 320` → 320x180, geçici mp4 silindi, `--fps 60` → çıkış 2.
- ✅ Eski RenderSandbox kontrolleri (1–17) geçiyor; vfxcli eski çıktıları değişmedi.
- ✅ **60 sn 1080p Detect: 1.09 sn** (ikinci koşu 1.13 sn; hedef ≤ 6). testsrc2 kesmesiz: 0 kesme.

### check.ps1 özeti
- 1. koşu: derleme kırık — `MyProject.UI\Editor\EditorForm.cs` (G26'nın yarım işi: `ImportWithProgressAsync`, `RebuildProjectMenu`, `AnswerRecoveryAsync` yok). 3 dk bekledim.
- 2. koşu: derleme geçti; KALANLAR: EditorUiSandbox (pencere başlığı — G26), EffectsSandbox (lightleak/shockring/sparks/speedlines altın kare yok, sparks ışık — G28;
  "SARS" arama, grup sırası — G29/G28), TimelineSandbox (G34), RenderSandbox ve VideoSandbox.
- RenderSandbox/VideoSandbox KALDI'ları **paralel sahte**: aynı anda başka bir check.ps1 aynı `%TEMP%\RenderSandbox` / `%TEMP%\VideoSandbox` klasörlerini silip yeniden kuruyordu
  ("Proje dosyası zaten var", "Video dosyası bulunamadı ...\VideoSandbox\rot.mp4"). Tek başına yeniden çalıştırdım: **RenderSandbox TÜM KONTROLLER GEÇTİ (89), VideoSandbox TÜM KONTROLLER GEÇTİ (162)**.

### Nasıl yapıldı / kararlar
- **Score:** showinfo puanı YAZMIYOR. Süzgece `metadata=print:key=lavfi.scene_score` eklendi (`select` ile `showinfo` arasına): her geçen kare için önce
  `lavfi.scene_score=0.724033`, sonra showinfo'nun `pts_time:1` satırı gelir; puan bekletilir, showinfo satırında kesme eklenir. Score yalnız metadata satırı yoksa NaN.
- **stderr:** FfmpegProcess stderr'i 64 KB'ta kestiği için (çok kesmeli videoda satırlar kaybolur) SceneDetector `Start`'tan hemen sonra `ErrorDataReceived`'e kendi
  satır okuyucusunu da bağlıyor (okuma yine asenkron, BeginErrorReadLine FfmpegProcess'te). Teorik yarış: abone olmadan önceki satırlar kaçabilir, ama ffmpeg ilk kare
  satırını ancak dosyayı açıp çözdükten sonra yazar. Daha temizi FfmpegProcess.Start'a satır geri çağırımı parametresi (bkz. istekler).
- İlerleme: `-progress pipe:1` out_time_us / süre (MediaImporter kalıbı). İptal: `ct.Register(ff.Kill)`; Job Object + PowerThrottling FfmpegProcess'ten.
- Eşik CLI'da aralık dışıysa **çıkış 2** (kullanım hatası; ParseInt kalıbıyla aynı). Kesme yoksa `--add-markers/--place` projeyi değiştirmez, çıkış 0, warnings'te öneri.
- Batch sırası: önce tüm işaretler, sonra tüm efektler. Çıktı = `apply` JSON'u + `cuts` + `commands` (uygulanan Batch, `apply` ile tekrar verilebilir).
- GIF `--height` verilirse geçici mp4'e uygulanır; GIF genişliği yine `--width`.

### git status --short (benim dosyalarım)
```
 M docs/VFXCLI.md
 M tools/RenderSandbox/Program.cs
 M tools/VideoSandbox/Program.cs        (ortak: G34'ün satırı da burada)
 M tools/vfxcli/Program.cs
?? MyProject.Video/GifEncoder.cs
?? MyProject.Video/SceneDetector.cs
```

### Sorunlar / tahminler
- RenderSandbox T14 "commands → 9 komut" G26/G31 komut eklerse kalır (benim değil).
- Gerçek telefon videosunda (yavaş kaydırma, flaş) 0.4 bazı yanlış kesme verebilir; 300 ms birleştirme tekrarları azaltır. Gerçek klip ölçümü yapılmadı.

### BM'den istekler
- `FfmpegProcess.Start`'a isteğe bağlı `Action<string> onStderrLine` parametresi (abonelik yarışını tümden kaldırır; FfmpegProcess.cs bana ait değil).
- check.ps1 paralel koşularda `%TEMP%\<Ad>Sandbox` klasörlerinin çakışması: koşu başına benzersiz klasör (ör. `%TEMP%\<Ad>Sandbox_<pid>`) düşünülebilir.

### Ne öğrendik? (öğrenciye)
ffmpeg'in `scene` puanı ardışık iki karenin ne kadar farklı olduğunu ölçer: piksellerin ortalama farkından hesaplanır, 0 "aynı kare", 1 "bambaşka görüntü" demek.
Kamera kayarken ya da biri yürürken ardışık kareler hâlâ çok benzer (puan genelde 0.1'in altında), kurgu kesmesinde ise bir anda başka bir sahne gelir (0.5–0.9).
Eşik 0.4 bu ikisinin arasında güvenli bir çizgi: hareketi kesme saymaz, sert kesmeleri kaçırmaz; yumuşak geçişler (fade) her karede az değiştiği için daha düşük eşik ister.
GIF bir karede en fazla 256 renk saklayabilir (videoda milyonlarca renk var); hazır genel palet videonun renklerine uymaz ve bantlanma çıkar.
Bu yüzden önce videoya özel 256 renk seçiyoruz (palettegen), sonra her pikseli o palete oturtup ara tonları noktalı desenle (dither) taklit ediyoruz (paletteuse).

### G32-b
- `vfxcli new` setMedia'ya `sourcePath` = girdi videonun tam yolu (`Path.GetFullPath`) veriyor (`tools\vfxcli\Program.cs`, CmdNew).
- RenderSandbox T14'e kontrol: `.vfxproj`'da `media.sourcePath` = girdi videonun tam yolu → GEÇTİ. RenderSandbox tek başına: TÜM KONTROLLER GEÇTİ (90), çıkış 0.
- `docs\VFXCLI.md`: "Proje dosyası = API" bölümü (`media.path` / `media.sourcePath` farkı; editör açıkken dışarıdan değişen .vfxproj canlı yüklenir, Ctrl+Z geri alır).
- Canlı yükleme davranışını kodda doğrulamadım (G26'nın UI işi); belgeye BM'nin tarifini yazdım.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay (G32-b ile). BM strict check.ps1 (tek başına, 2026-10-24): çıkış 0, 13 sandbox, ~5,5 dk. 60 sn 1080p Detect 1,09 sn. scene_score metadata=print ile alınıyor. İstekler: FfmpegProcess.Start'a satır geri çağırımı (abonelik yarışı) ve sandbox başına benzersiz %TEMP% klasörü → M2 sonraki dalga adayı. G32-b: vfxcli new sourcePath yazıyor, VFXCLI.md "Proje dosyası = API".
