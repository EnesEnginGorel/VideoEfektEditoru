# G20 · Oynatma kafası sağlamlaştırma: sürüklerken gecikme ve "geri atma"

| Alan | Değer |
|---|---|
| Dalga | 6 |
| Bağımlılık | G12 ✅, G14 ✅ (commit d614d6a) |
| Boyut | orta (effort high: iş parçacığı + ölçüm) |
| Durum | 📝 prompt hazır |

> Öğrencinin bulgusu: "timeline'da başa alırken baya yavaş veya kendini geri atıyor". BM ölçümü (60 sn 1080p, GOP 15, sondan başa 1 sn'de 60 fare
> hareketi benzetimi; betik: scratchpad `seek_measure.ps1`): **60 Seek → 60 ffmpeg yeniden başlatması (~85 ms/adet)**; fare 0'a vardığında kafa hâlâ
> 1469. karede; kafa 0'a fare bırakıldıktan **4,2 sn** sonra ulaşıyor. Kök neden: PreviewPlayer kuyruğu Seek'leri BİRLEŞTİRMİYOR (FIFO, hepsi
> çalışıyor) ve oynatma kafası (TransportBar.PlayheadMs → player.CurrentFrame) kuyruğun gerisinden çiziliyor. G21 ile AYNI ANDA çalışır.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi oku (özellikle "İş parçacığı", "Test"). Bu promptla çelişirse bu prompt geçerlidir.
- Değiştireceğin kod: MyProject.Engine\Preview\PreviewPlayer.cs, MyProject.UI\Editor\TransportBar.cs, MyProject.UI\Editor\Timeline\TimelineView.cs
  (YALNIZ oynatma kafası/seek/zamanlayıcı kısımları), MyProject.UI\Editor\EditorForm.cs (yalnız SeekToMs, ProcessCmdKey, OnActivated);
  test: tools\RenderSandbox\Program.cs (yeni bölüm), tools\TimelineSandbox\Program.cs, tools\EditorUiSandbox\Program.cs (yalnız gerekirse).
- AYNI ANDA başka bir worker (G21 · tema ve kontrol kiti) çalışıyor. Onun dosyaları: MyProject.UI\UiTheme.cs, MyProject.UI\Controls\ (yeni),
  MyProject.UI\Program.cs, MyProject.UI\MainMenuExtras.cs, tools\ThemeUiSandbox (yeni), MyProject.sln/.slnx. Bunlara DOKUNMA.
  G21, UiTheme'deki renk ALANLARINI özelliğe çevirebilir (okuma kodu aynı kalır: UiTheme.Surface). Derleme kırılırsa bekle, yeniden dene; raporda yaz.
  EditorUiSandbox'a G21 de dokunabilir: düzenlemeden HEMEN önce yeniden oku, yalnız kendi kontrollerini ekle.
- check.ps1'i G21 de çalıştırabilir: aynı anda iki check.ps1 ortak %TEMP% klasörlerini silip sahte KALDI üretebilir. KALDI görürsen önce tek başına
  ilgili sandbox'ı yeniden çalıştır; raporda belirt. MyProject.UI.exe açıksa KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Sorun (başmühendis ölçtü)
60 sn'lik 1080p videoda oynatma kafasını sondan başa 1 sn'de sürüklemek (60 fare hareketi, her biri Seek):
- 60 Seek kuyruğa ayrı ayrı giriyor ve HEPSİ sırayla çalışıyor; geri sarmanın her biri ffmpeg okuyucusunu yeniden başlatıyor (~85 ms) → 60 yeniden başlatma.
- Kafa, player.CurrentFrame'den (yani EN SON İŞLENEN seek'ten) çiziliyor: fare 0'dayken kafa 1469. karede; fare bırakılınca kafa 4,2 sn boyunca
  geriye doğru "kendi kendine" kayıyor. Öğrenci bunu "yavaş ve kendini geri atıyor" diye gördü.

## Görev
1. PreviewPlayer — seek'leri birleştir ("son istek kazanır"):
   - Seek(frame): istenen kareyi bir alanda tutar (Interlocked) ve kuyrukta zaten bekleyen bir "uygula-seek" eylemi YOKSA bir tane ekler. Eylem çalışınca
     o anki EN SON istenen kareye gider. Böylece kuyruk birikmez: render iş parçacığı her döngüde yalnız en güncel konumu çizer.
   - public long TargetFrame: kullanıcının en son istediği kare (Seek/StepFrames anında, UI iş parçacığında güncellenir). Oynarken = CurrentFrame.
     Seek işlendikten ve oynatma ilerledikçe CurrentFrame ile eşitlenir.
   - StepFrames(delta) TargetFrame'e göre hesaplar (art arda ok tuşları birikir, eski CurrentFrame'e göre değil). Sınırlar 0..FrameCount−1.
   - Play() sırasında Seek: oynatma yeni konumdan sürer (bugünkü davranış korunur).
   - Önizleme önbelleği (60 ham kare) aynen kalır; geri sarma önbellekteyse ffmpeg yeniden başlatılmaz (bugünkü gibi).
   - Türkçe yorum: neden birleştirme gerekiyor (60 → ≤ 12 yeniden başlatma), "son istek kazanır" ile ThumbnailRenderer'daki aynı fikir.
2. Oynatma kafası her yerde İSTENEN konumu göstersin:
   - TransportBar.PlayheadMs ve etiket/kaydırıcı → player.TargetFrame. Kaydırıcı, kullanıcı tutuyorken (Capture) ya da klavyeyle değiştirirken koddan geri
     atanmasın. Zaman etiketi istenen anı yazar.
   - TimelineView kafası PlayheadNow'dan (zaten getter) çizilir → artık TargetFrame'den gelir; sürüklerken fare ile kafa AYNI x'te kalır.
   - Oynatırken kafa akıcı ilerlesin: TransportBar ve TimelineView zamanlayıcıları oynatma sırasında 33 ms, dururken 150 ms. TimelineView yalnız eski ve
     yeni kafa şeridini (birkaç px genişlik + cetvel) Invalidate etsin, tüm kontrolü değil.
3. Kısayollar: Home → 0. kare, End → son kare (ProcessCmdKey → TransportBar.HandleKey). Kısayol listesi neredeyse (araç ipucu/durum) oraya ekle.
4. G12'den kalan küçük: EditorForm.OnActivated kullanıcı efektlerini yeniden okuyunca, efektler GERÇEKTEN değiştiyse (kodlar + SkSL metinleri imzası farklı)
   Player.SetDocument(Session.Snapshot()) çağırsın; değişmediyse çağırmasın (her pencere etkinleşmesinde yeniden hazırlama yok).

## Testler
RenderSandbox — yeni bölüm "16) Sürükleyerek arama (scrub)": test videosunu kendin üret (ffmpeg testsrc2, 1280x720, 30 fps, 20 sn, -g 15 — çalışma
kopyası GOP'u gibi; %TEMP%\RenderSandbox altında, varsa yeniden kullan). PreviewPlayer'ı (BuiltInEffectSource, boş belge) açıp sondan başa 1 sn'de 60 Seek
(16–17 ms arayla) gönder:
  a. Her Seek'ten hemen sonra TargetFrame == istenen kare (60/60).
  b. Son Seek'ten (0) sonra CurrentFrame 0'a ≤ 300 ms içinde ulaşıyor (önce 4200 ms). VFX_PERF_STRICT=1 değilse yalnız UYARI.
  c. ReaderRestarts artışı ≤ 15 (önce 60).
  d. Sürükleme süresince en az 5 farklı kare çizildi (FramesRendered artışı ≥ 5): kullanıcı sürüklerken görüntü de değişiyor.
  e. StepFrames(+1) × 10 art arda (bekleme yok) → TargetFrame = başlangıç + 10, işlendikten sonra CurrentFrame aynı.
  f. Oynarken Seek(ortası) → oynatma o konumdan sürer (≥ 300 ms sonra CurrentFrame > ortası).
  Ölçümleri yaz (önce/sonra: yeniden başlatma, 0'a varış ms).
TimelineSandbox: kafa çizimi TargetFrame'den: sahte oyuncu/Seek ile kafa x'i istenen ms'ye eşit (±1 px); Home/End. Mevcut kontroller GEÇMEYE DEVAM etmeli.
EditorUiSandbox: OnActivated iki kez → kullanıcı efektleri değişmediyse SetDocument çağrılmadı (sayaç/kanca), değiştiyse çağrıldı. Mevcut kontroller geçmeli.

## DOKUNMA
- G21'in dosyaları (yukarıda). Effects, Video, BLL, DAL, Entities. Engine'de yalnız PreviewPlayer.cs. TimelineView'da öğe sürükleme/çizim mantığı
  (yalnız kafa ve zamanlayıcı). _PLANLAMA\ içinde yalnız bu dosyanın "WORKER RAPORU". git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (G21'in yarım sandbox'ı yüzünden kalırsa: kendi sandbox'ların tek tek GEÇTİ + raporda açıklama)
- [ ] RenderSandbox 16a–f GEÇTİ; önce/sonra sayıları raporda (yeniden başlatma 60 → ?, 0'a varış 4200 ms → ?)
- [ ] TimelineSandbox ve EditorUiSandbox yeni kontrolleri GEÇTİ
- [ ] Elle denenebilecekse (uygulama açıksa dokunma): yoksa raporda "elle denenmedi"

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, Bitti sayılır ✅/❌, ölçümler, `git status --short`, belirsiz noktalar, ve öğrenciye
"Ne öğrendik?" (3–5 cümle: kuyrukta biriken istekler neden gecikme ve "geri atma" yaratır; "son istek kazanır" ve "istenen konum ≠ çizilen kare" ayrımı).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Ölçüm betiğim: `C:\Users\Gly\AppData\Local\Temp\claude\C--Proje\a219e474-f076-4fdf-b87f-6c912fffdcc6\scratchpad\seek_measure.ps1` (60 sn 1080p `seek_60s.mp4`).
  Düzeltmeden sonra aynı betiği yeniden çalıştır: yeniden başlatma ≤ 15, varış ≤ 300 ms. (Betik "gösterilen" için CurrentFrame okuyor; TargetFrame'i de ekle.)
- Elle (öğrenciyle): uzun gerçek klipte kafayı hızla ileri-geri sürükle; Home; oynatırken kafa akıcı mı.
- Sonraki iyileştirme adayı (gerekirse): sürüklerken anahtar kareye yuvarlanan hızlı arama (`-noaccurate_seek`), bırakınca tam kare.

---

## WORKER RAPORU

**Sonuç:** G20 uygulandı. `check.ps1` çıkış 0 ("SONUC: TUM KONTROLLER GECTI (11 sandbox)"). Commit atılmadı.

### Değişen dosyalar
- `MyProject.Engine\Preview\PreviewPlayer.cs` — seek birleştirme (`RequestTarget` / `ApplySeek`, "son istek kazanır"), `TargetFrame`, `StepFrames` istenen kareye göre, `SyncTargetToCurrent` (oynatma/açma kareyi kendisi değiştirince), tanı sayacı `DocumentUpdates`.
- `MyProject.UI\Editor\TransportBar.cs` — `PlayheadMs`, kaydırıcı ve etiket `TargetFrame`'den; oynarken 33 ms / dururken 150 ms zamanlayıcı; Home/End.
- `MyProject.UI\Editor\Timeline\TimelineView.cs` — yalnız kafa/zamanlayıcı: hareket varken 33 ms, 4 tık kıpırdamazsa 150 ms; yalnız eski+yeni kafa şeridi `Invalidate`; `SeekTo` sonrası kafa zamanlayıcıyı beklemeden hemen güncellenir.
- `MyProject.UI\Editor\EditorForm.cs` — `OnActivated` → yeni `SyncUserEffects()`: kullanıcı efektlerinin imzası (kodlar + SkSL metinleri) değiştiyse `Player.SetDocument`, değişmediyse hiçbir şey. Shader editörü `Saved` yolu imzayı da günceller. (`ProcessCmdKey` değişmedi: Home/End zaten `_transport.HandleKey`'e gidiyor.)
- Testler: `tools\RenderSandbox\Program.cs` (bölüm 16), `tools\TimelineSandbox\Program.cs` (bölüm 15), `tools\EditorUiSandbox\Program.cs` (13b, 13c + `TestEditorForm.RaiseActivated`).

### Bitti sayılır
- [x] check.ps1 → çıkış 0 (11 sandbox hepsi geçti; G21 ile çakışma/sahte KALDI yaşanmadı)
- [x] RenderSandbox 16a–f GEÇTİ
- [x] TimelineSandbox (61 kontrol) ve EditorUiSandbox (126 kontrol) yeni kontrolleri GEÇTİ, eskiler de geçiyor
- [ ] Elle denenmedi (uygulama penceresi açık olabileceği için dokunulmadı)

### Ölçümler (1280x720, 20 sn, GOP 15, 60 Seek / 1000 ms)
| | Önce (BM ölçümü, 60 sn 1080p) | Sonra |
|---|---|---|
| ffmpeg yeniden başlatma | 60 | 14–15 (4 koşu: 14, 14, 14, 15) |
| Son Seek'ten 0. kareye varış | 4200 ms | 44–75 ms |
| Sürüklerken çizilen kare | – | 14–15 |
| Seek sonrası `TargetFrame` | – | 60/60 anında istenen kare |

### `git status --short` (benim dosyalarım)
`M PreviewPlayer.cs, EditorForm.cs, TimelineView.cs, TransportBar.cs, tools\{EditorUiSandbox,RenderSandbox,TimelineSandbox}\Program.cs` (+ G21'in `UiTheme.cs`, `Controls\`, `Settings\`, `Theme\` dosyaları, bana ait değil).

### Belirsiz noktalar / dikkat
1. **16c sınırı sıkı:** yeniden başlatma 14–15, sınır ≤ 15. Sayı süreyle sınırlı (1 sn / ~70 ms ≈ 14). Daha hızlı makinede 16'ya çıkabilir (fark edilebilir bozulma değil, yalnız kapı). Gerekirse sınır 20'ye çekilebilir ya da sürüklerken `-noaccurate_seek` (BM'nin sonraki aday notu) uygulanabilir.
2. **Home/End yazı kutusunda:** `HandleKey` başka kısayollar gibi odağa bakmıyor; Home/End yazı kutusu/ComboBox/NumericUpDown odaktayken satır başı/sonu için **işlenmez** (yalnız bu ikisine koruma ekledim; Space/oklar eskisi gibi). Sandbox'ta test için `form.ActiveControl = Timeline` verildi.
3. **Kısayol listesi:** projede kısayol listesi/araç ipucu yok, o yüzden Home/End için ayrı bir yere yazılmadı.
4. `TimelineView` oynatma durumunu bilmediği için "oynarken 33 ms" kafa hareketinden çıkarılıyor (hareket varsa 33 ms, 4 tık duruşta 150 ms); `EditorForm.Attach` imzasına dokunmamak için böyle yaptım.
5. Home/End testi TimelineSandbox yerine EditorUiSandbox'ta (gerçek medya orada var). TimelineSandbox'ta kafa x'i ve çizilen piksel testi var. `UiTheme` internal olduğu için testte `Danger` rengi yansımayla okunuyor.
6. Önceki 4200 ms/60 sayıları BM ölçümünden; eski kodu geri yükleyip ayrıca ölçmedim (stash/geri alma yasak).

### Ne öğrendik?
Kuyrukta biriken istekler gecikme yaratır: fare saniyede 60 "oraya git" derse ve hepsi sırayla çalışırsa, her biri ~85 ms süren ffmpeg yeniden başlatması yüzünden iş 4 sn sürer; ara konumların hiçbiri artık kimseye lazım değildir. "Son istek kazanır" ile yalnız en güncel hedef saklanır, işçi her turda ona gider, ara istekler ezilir. "Geri atma" ise kafayı çizilen kareden (işçinin yetiştiği yer) çizmekten çıkıyordu; kafa **istenen** konumu göstermeli (`TargetFrame`), çizilen kare ise arkadan yetişen bir sonuçtur. İkisini ayırınca kafa fareyle birlikte kalır, görüntü gecikse bile geri kaymaz.

G20-b: 16c sınırı 20 (yeniden başlatma ≤ 20, yorumda nedeni yazılı; 16b'nin 300 ms sınırına dokunulmadı). Yalnız `tools\RenderSandbox\Program.cs` değişti. RenderSandbox tek başına bir kez çalıştırıldı: TÜM KONTROLLER GEÇTİ (60); yeniden başlatma 14, 0'a varış 31 ms. Commit atılmadı.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY (G20-b ile: 16c sınırı 15 → 20)**
- BM strict koşusu: check.ps1 çıkış 0, 12 sandbox, 128 sn. RenderSandbox 16: yeniden başlatma 15 (sınır 15 — tam sınırda → G20-b), 0'a varış 33 ms.
- BM kendi betiği (60 sn **1080p**, 60 Seek / 1 sn): yeniden başlatma **60 → 12**, fare bırakıldıktan sonra 0'a varış **4228 → 63 ms**; her örnekte
  kafa (TargetFrame) = istenen kare, çizilen kare 30–150 kare arkadan yetişiyor (beklenen).
- Kod: `_targetLock` altında hedef + "kuyrukta/kirli" bayrakları, en fazla bir ApplySeek; oynatma/açma SyncTargetToCurrent (bekleyen istek varsa dokunmaz);
  StepFrames hedefe göre birikir; Home/End yazı kutularında satır başı/sonu için bırakılıyor. OnActivated imza kontrolü + DocumentUpdates sayacı.
- Elle (sağlamlaştırma günü): uzun gerçek klipte hızlı ileri-geri sürükleme, Home, oynarken kafa akıcılığı.
