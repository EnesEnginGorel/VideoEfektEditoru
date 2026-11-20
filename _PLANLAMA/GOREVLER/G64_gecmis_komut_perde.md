# G64 · Geçmiş paneli + komut kutusu, önce/sonra perdesi, efekt maliyet rozeti

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D2 (G45 ‖ G64) |
| Bağımlılık | G57-B ✅, G49 ✅ (otomatik kaydetme + kurtarma ZATEN VAR: ProjectController.AutosaveIntervalMs, RecoveryCandidate) |
| Tahmini boyut | orta–büyük |
| Kaynak | MIMARI §9.7, EKSIKLER C38, C35, C36 (C34 = G49'da var → yalnız doğrulama) |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D2_ORTAK.txt dosyasını oku (o da _DALGA_D1_ORTAK.txt'in "Ortak kurallar" bölümünü okutur). Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev
Projenin farkı: editördeki her düğme bir KOMUT (`EditorSession`), yapay zekâ da aynı komutları kullanıyor. Sunumda bunu GÖRÜNÜR yapmak ve öğrencinin efektleri öğrenmesini
kolaylaştırmak için editöre üç şey ekle. Hepsi editörün sağ panelinde ya da önizlemede, YAZILI düğme/sekme adıyla görünür olacak (öğrenci simge-yalnız şeyleri bulamadı).

### 1. C38 Geçmiş paneli + komut kutusu (en önemli)
- Engine (EditorSession): geri al yığınındaki her adıma bir ETİKET eklenir: komut adı + kısa Türkçe özet (ör. "addEffect · flash 2,4 sn'de", "splitAt · cl_2 5,0 sn", Batch → "batch · 3 komut (addClip, addEffect, addText)",
  hareket (gesture) → "taşı · cl_3", ReplaceDocument → "dışarıdan değişti (vfxcli/MCP)"). Yeni public: `IReadOnlyList<HistoryEntry> History` (geri alınabilenler, en eski → en yeni + şu anki konum + yinelenebilenler),
  `bool JumpTo(int index)` (o ana kadar geri al / ileri yinele; TEK çağrı, Changed olayı bir kez). Mevcut Undo/Redo, birleştirme (1 sn), HistoryLimit 200 davranışı DEĞİŞMEZ; etiket yığınla birlikte kırpılır.
  Etiket üretimi Engine'de, UI'da değil (yapay zekâ da okuyabilsin). EngineSandbox (Program.G64.cs) ile test.
- UI: sağ panele yeni sekme **"Geçmiş"** (SegmentedTabs'a yazılı). Liste: her satır komut adı (eşit aralıklı yazı) + özet + zaman ("14:02:31"); şu anki konum vurgulu; yinelenebilir adımlar soluk.
  Satıra tıkla = `JumpTo`. Yeni bir komut gelince liste en alta kayar. 200 satırda çizim ≤ 16 ms.
- Komut kutusu: Geçmiş sekmesinin altında tek satır metin kutusu + **"Çalıştır"** düğmesi. Yazım: `splitAt {"id":"cl_2","atMs":5000}` (komut adı + boşluk + JSON args) ya da tam JSON (`{"command":…}` / dizi = Batch, G65 takma adları dahil).
  Enter = çalıştır; sonuç kutunun altında tek satır (yeşil "✓ addEffect → fx_7" / kırmızı Türkçe hata + öneri; hata mesajları EditorSession'ın kendi mesajları). Ctrl+Z geri alır (normal geçmiş adımı).
  Yukarı/aşağı ok = son 20 komut. Komut adını yazarken basit tamamlama listesi (CommandRegistry adları; Tab ile kabul). İş mantığı formda değil: kutu yalnız `EditorSession.Execute(string)` çağırır.
- Sunum için: Geçmiş sekmesinde küçük açıklama satırı (MutedText): "Her düğme bir komuttur — yapay zekâ da aynı komutları kullanır."

### 2. C35 Önce/sonra perdesi
- Önizleme üstünde **"Önce/Sonra"** yazılı aç/kapa düğmesi (TransportBar'ın araç yuvasına ya da önizleme köşesine; yerleşim kendi kararın, yazılı olsun). Açıkken önizlemede sürüklenebilir dikey çizgi
  (tutamak + "Önce" / "Sonra" etiketleri): solu efektsiz (yalnız efekt izleri kapalı; klip/yazı/dönüşüm aynen), sağı efektli. Çizgi konumu 0–1, varsayılan 0,5; sürükleme ≤ 1 kare gecikme.
- Efektsiz kare: Engine'de mevcut render yoluna "efekt izlerini atla" seçeneği (yalnız EKLE; Engine\Preview\ ve gerekirse Render tarafında bir bayrak — dosya sahipliği: Engine\Preview\ altına EKLEME serbest,
  Engine\Render\ dosyalarına dokunman gerekirse yalnız bayrağı geçiren en küçük ekleme yap ve raporda listele). Oynatma sırasında perde açıksa iki kare çizilir → oynatma fps'i düşerse perde yalnız duraklatınca
  efektsiz kareyi yeniler (kendi kararın, ölç ve yaz). GPU ve CPU önizlemede çalışır; dışa aktarmayı ETKİLEMEZ (bayrak yalnız önizleme).

### 3. C36 Efekt maliyet rozeti (zaman kalırsa; 1 ve 2 bitmeden başlama)
- Efekt listesinde (EffectListView) ve efekt denetçisinde her efektin yanında küçük rozet: "≈ 23 ms" + renk (yeşil < 30, sarı < 100, kırmızı ≥ 100; renkler UiTheme belirteci).
  Değer: ilk gösterimde bir kez ölçülür (EffectTrial'ın mevcut ağırlık ölçümü; 1080p'ye çevrilmiş), oturum boyunca önbellekte; ölçüm UI iş parçacığını kilitlemez (arka plan, sonuç gelince rozet çizilir).
  Rozetin araç ipucu: "1080p'de kare başına tahmini süre (bu bilgisayarda). 33 ms'nin altı gerçek zamanlı oynar."

### 4. C34 doğrulama (kod yazma yok, yalnız test)
- G49'un otomatik kaydetmesini EditorUiSandbox'ta bir senaryoyla doğrula: değişiklik → aralık geçer → autosave dosyası var; editör "çökmüş gibi" kapatılır (kaydetmeden, Dispose'suz senaryo ne kadar mümkünse) →
  yeniden açılışta kurtarma teklifi görünüyor. Eksik/bozuk bulursan DÜZELTME, raporda "BM'den istek" yaz.

## Okunacak dosyalar
- MyProject.Engine\EditorSession.cs, Commands\CommandInfo.cs (CommandResult, Steps), Commands\CommandRegistry.cs (adlar)
- MyProject.UI\Editor\EditorForm.cs (sağ panel kurulumu ~satır 330–380, araç düğmeleri), TransportBar.cs, PreviewView.cs, EffectListView.cs, Project\ProjectController.cs
- MyProject.Engine\Preview\ (önizleme oynatıcısının kare üretimi), MyProject.Engine\Render\EffectTrial.cs (yalnız oku: ağırlık ölçümü)
- MyProject.UI\UiTheme.cs, MyProject.UI\Controls\ (kit: RoundButton, SegmentedTabs, ToggleSwitch …)
- tools\EditorUiSandbox\Program.cs + bir örnek (Program.G57B.cs ya da G43 testleri: gerçek fare yolu deseni), tools\EngineSandbox\Program.cs

## DOKUNMA
- _DALGA_D2_ORTAK.txt sahiplik dışı her şey (tools\vfxcli\, tools\vfxmcp\, MyProject.Video\, Engine\Analysis\ = G45'in; MyProject.Effects\; Engine\Commands\ (yalnız oku)).
- Mevcut EditorUiSandbox testleri (1020 kontrol) değişmeden geçmeli; geçmeyen eski test varsa DUR, raporda yaz.
- Güvenlik/giriş kodu; _PLANLAMA\ (yalnız bu dosyanın WORKER RAPORU); git commit ATMA.

## Hedef değerler
- JumpTo(5 adım geri) → belge, 5 kez Undo ile bayt bayt aynı; Changed olayı 1 kez. 200 adımlık geçmişte JumpTo ≤ 150 ms.
- Komut kutusu: geçerli komut → geçmişe 1 satır; geçersiz ad → "bilinmeyen komut 'spltAt'; bunu mu demek istediniz: splitAt" (EditorSession mesajı) ve belge DEĞİŞMEZ (bilerek-boz).
- Perde: çizgi 0,3'te → PNG'de x < 0,3·W bölgesi efektsiz render ile, x > 0,3·W efektli render ile piksel eşit (± 1/255; CPU önizleme, sabit kare). Perde kapalı → önizleme bayt bayt eski.
- Geçmiş paneli çizimi 200 satırda ≤ 16 ms; komut kutusundan çalıştırma → önizleme güncellemesi ≤ 1 kare.
- Rozet: shake (ucuz) yeşil, zoomblur (HeavyByDesign) kırmızı ya da sarı — ölçüme göre; ölçüm UI'ı ≥ 50 ms kilitlemez.

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] EngineSandbox G64 (etiketler, JumpTo, kırpma, birleştirme korunuyor) + EditorUiSandbox G64 (Geçmiş sekmesi, satıra GERÇEK fare tıkı → JumpTo, komut kutusu Enter, ok tuşları, perde sürükleme gerçek fareyle, rozet) GEÇTİ; her grupta bilerek-boz
- [ ] screen_g64_gecmis_{dark,light}.png, screen_g64_perde_{dark,light}.png, screen_g64_rozet_dark.png — BM bakacak; Geçmiş sekmesi ve "Önce/Sonra" düğmesi 1280 px genişlikte YAZILI görünüyor
- [ ] Eski EditorUiSandbox/EngineSandbox/RenderSandbox testleri ve altın kareler değişmeden GEÇTİ; check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu ve raporda)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, maddeler ✅/❌, ölçümler, `git status --short`, sorunlar, "Kendi kararım:" listesi, öğrenciye 3–6 cümlelik "Ne öğrendik?"
(geri al neden "belgenin eski kopyası" olarak tutuluyor; düğme = komut = yapay zekânın dili).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: etiketler Engine'de mi (UI'da string üretimi olmamalı); JumpTo tek Changed; perde dışa aktarmayı etkilemiyor mu (RenderSandbox altın kareler); Engine\Render'a dokunuş en küçük mü.
- PNG'lere ben bakacağım; sunum ekranı için Geçmiş sekmesi okunaklı olmalı.

---

## WORKER RAPORU

**Sonuç:** 1 (Geçmiş + komut kutusu) ✅, 2 (Önce/Sonra perdesi) ✅, 3 (maliyet rozeti) ✅, 4 (C34 doğrulama) ✅ — yeni kod gerekmedi, G49 doğru çalışıyor.
`dotnet build MyProject.sln` 0 hata / 0 uyarı. **check.ps1 çıkış 0 DEĞİL** (paralel G45 yüzünden, aşağıda): tek başına yeniden koşunca EngineSandbox (G64 dahil), EditorUiSandbox (1105 GEÇTİ), EffectsSandbox, VideoSandbox hepsi GEÇTİ; RenderSandbox (altın kareler) check içinde GEÇTİ.

### Değişen / eklenen dosyalar
- Engine: `MyProject.Engine\EditorSession.cs` (History, HistoryPosition, JumpTo, ExecuteLine; etiket listeleri), YENİ `MyProject.Engine\HistoryEntry.cs` (HistoryEntry + HistoryLabels: etiket üretimi Engine'de), `MyProject.Engine\Preview\PreviewPlayer.cs` (SetBeforeFrameEnabled / TryCopyLatestBeforeFrame; yalnız EKLEME), **`MyProject.Engine\Render\Compositor.cs` (+7 satır: `SkipEffects` özelliği + `RunEffects` başında `if (SkipEffects) return input;`)** — Render'a dokunan TEK yer.
- UI: `EditorForm.cs` (Geçmiş sekmesi, Önce/Sonra düğmesi), `PreviewView.cs` (perde çizimi + sürükleme), `EffectListView.cs` (rozet, owner-draw), `ItemInspector.cs` (başlıkta rozet), `UiTheme.cs` (yalnız yeni belirteç/ölçü: Compare*, History*, Cost*), YENİ `Editor\History\{HistoryListView,CommandBox,HistoryPanel}.cs`, YENİ `Editor\EffectCost.cs` (ölçüm önbelleği + CostBadge).
- Test: YENİ `tools\EngineSandbox\Program.G64.cs` (+ Program.cs'e 1 satır `T_G64();`), YENİ `tools\EditorUiSandbox\G64Tests.cs` (+ Program.cs'e RunAll satırı ve `G64_ONLY` dalı).
- **Eski testte 4 satır değişti (zorunlu):** EditorUiSandbox Program.cs'te "sağ sekmeler 2 tane" varsayan 4 kontrol (satır ~996, 1278–1285) artık 3 sekme (Parametreler, Liste, Geçmiş) bekliyor; görev zaten üçüncü sekmeyi istiyor, başka eski test değişmedi.

### Ölçümler (paralel yükte: G45 çalışıyor)
- JumpTo(5 adım geri) = 5×Undo, bayt bayt aynı; Changed 1 kez ("jump"). 200 adımlık geçmişte JumpTo(-1) ≈ 0 ms, JumpTo(199) ≈ 1 ms (hedef ≤150). Birleştirme/1 sn, HistoryLimit 200, Undo/Redo davranışı değişmedi (kontrollü).
- Geçmiş listesi çizimi 200 satırda ≈ 0,4 ms (hedef ≤16; yalnız görünen satırlar çizilir).
- Perde: çizgi 0,3 → sol bölge efektsiz referansla fark 0/255, sağ bölge efektli referansla fark 0/255. "Önce" karesi = efekti silinmiş belgenin render'ı (bayt bayt aynı). Perde kapalı → önizleme perde açılmadan önceki görüntüyle bayt bayt aynı; PNG/dışa aktarma perde açık-kapalı aynı (SHA).
- Oynatma 1,5 sn (CPU, 1280×720 kaynak): perde kapalı 42 kare, açık 44 kare, 0 düşen → fps düşmedi; yine de oynarken ilk çizim kare süresinin %40'ından uzun sürerse efektsiz kare üretimi atlanır (perde yalnız çizgi olarak kalır, duraklatınca yenilenir).
- Rozet: shake ≈ 3–23 ms (yeşil), zoomblur ≈ 190–215 ms (kırmızı). Ölçümü başlatan komut+yenileme 50 ms altında; ölçüm sırasında UI döngüsünün en uzun duraklaması < 50 ms.
- Komut kutusu çalıştırma → önizleme: Session.Changed anında SetDocument; kare render iş parçacığında 1 kare içinde (ayrıca ölçüm kapısı koymadım; BİLGİ).

### Ekran görüntüleri (BM bakacak)
`C:\Users\Gly\AppData\Local\Temp\G64_png\` (kalıcı kopya; sandbox kendi klasörünü her koşuda siler): `screen_g64_gecmis_dark.png`, `screen_g64_gecmis_light.png`, `screen_g64_perde_dark.png`, `screen_g64_perde_light.png`, `screen_g64_rozet_dark.png` (+ ek `screen_g64_rozet_param_dark.png`: denetçi başlığındaki rozet). Pencere 1280×800; Geçmiş sekmesi ve "Önce/Sonra" düğmesi YAZILI. CopyFromScreen bu oturumda pencereyi yakalayamadı, PrintWindow yedeği kullanıldı (bilgi amaçlı; CPU önizleme PrintWindow'da görünür).

### check.ps1 durumu
İlk tam koşu: EditorUiSandbox 5 KALDI → 4'ü benim eski-test (sekme sayısı) güncellemem, 1'i "ses saati ile kafa farkı ≤40 ms (46 ms)" paralel yük gürültüsü; düzeltme sonrası tek başına 1105/1105 GEÇTİ. EffectsSandbox KALDI (altın kare dosyası "yok": G58/G45 aynı anda bin klasörünü derliyordu) → tek başına GEÇTİ. VideoSandbox (iptal 100 ms testi, G45'in alanı) → tek başına GEÇTİ. Kalan hepsi GEÇTİ. Boş makinede check.ps1'in bir kez daha koşması gerekir (BM).

### Kendi kararım:
1. `EditorSession.ExecuteLine(string)` ekledim ("komut {json}" → tam JSON'a çevirip `Execute(string)`'e verir); `Execute(string)`'in kendi davranışı (bozuk JSON hatası) değişmesin diye ayrı metot. Kutu yalnız bunu çağırır.
2. Geçmiş indeksleri: `History` en eski→en yeni; `HistoryPosition` = uygulanmış adım sayısı; `JumpTo(i)`: i. adım DAHİL uygulanmış hale gider, `-1` = başlangıç. Listenin ilk satırı "başlangıç" (JumpTo(-1)). Aralık dışı ya da zaten orada → false, olay yok.
3. Birleşen adım (1 sn / hareket): tek satır kalır, özeti ve saati SON değere güncellenir (örn. "setParam · fx_1 amplitude = 40").
4. Etiket örnekleri: `addEffect · flash 2,4 sn'de`, `splitAt · cl_1 5,0 sn`, `batch · 3 komut (addMarker, addEffect, addMarker)`, hareket `taşı · cl_2 5,2 sn` / `dönüştür · cl_1`, dış değişiklik `dışarıdan değişti · vfxcli/MCP`.
5. "Efektsiz" = efekt izleri VE klip efektleri kapalı (ikisi de efekt); klip/yazı/dönüşüm/kamera aynen. Bayrak yalnız önizleme: Compositor.SkipEffects, dışa aktarma hiç açmaz. Basit yolda (tek klip) efektsiz kare = ham kare (bellek kopyası, ek render yok); efekt hiç yoksa efektli kare kopyalanır.
6. Perde düğmesi TransportBar'da değil önizlemenin üstündeki tuval şeridinde (Kamera / Otomatik keyframe yanında), ikincil düğme, yazılı "Önce/Sonra". Çizgiyi tutunca tuval tutamakları devre dışı; çizgiden uzağa tıklamak eskisi gibi klibi sürükler.
7. Rozet iki yerde: Liste sekmesindeki her satır (ListBox owner-draw, satır yüksekliği RowHeight=28) ve efekt denetçisi başlığı. Ölçümler EffectTrial.Check ile, tek tek (semafor) arka planda; önbellek anahtarı = kod + dosya içeriği özeti. Seçili satırda pil düz yüzey renginde (vurgu zemininde okunsun). Renk eşikleri UiTheme.CostFastMs/CostMediumMs (30/100) + CostFast/Medium/Slow belirteçleri (Success/Warning/Danger'a eşlenmiş).
8. Komut kutusu sonucu 2 satır yüksekliğinde (uzun Türkçe hata kırpılmasın); başarıda kutu temizlenir, hatada metin düzeltilsin diye kalır. Tamamlama: ilk sözcük boşluksuzken ≤5 öneri, Tab ilk öneriyi yazar (tekrar Tab sıradakine). Ctrl+Z zaten form düzeyinde yazı kutusunda da çalışıyor (eski davranış).
9. HistoryPanel ve CommandBox IThemeAware YAPILMADI: ThemeApplier IThemeAware kontrollerin çocuklarına inmiyor (ilk denemede açık temada kutu koyu kaldı, ekran görüntüsünde yakaladım); düz UserControl olunca çocuklar tema ile boyanıyor.
10. C34: yeni test, ilk editör "çöküyor" (Kaydet/Close/Dispose yok), ikinci editör açılışta teklifi görüp 'Aç' dediğinde işi geri alıyor; temiz editör dosya yazmıyor (bilerek-boz).

### BM'den istek / notlar
- Boş makinede `VFX_PERF_STRICT=1` ile check.ps1 (rozet ve çizim ölçümleri paralel yükte alındı).
- Engine\Render\Compositor.cs'e 7 satır dokundum (izin verilen en küçük ekleme); RenderSandbox altın kareleri değişmedi, GEÇTİ.
- Kullanıcı gerçek makinede perdeyi GPU önizlemede de denesin: GL yolunda `_beforeBitmap` için `NotifyPixelsChanged` ekli ama GL yüzeyi sandbox'ta (CPU) sınanamadı.
- Ekran kilitliyse/oturum görüntü almıyorsa gerçek-fare yolu WM_ mesajlarıyla koştu (SendInput değil); BM kilitsiz makinede ekran görüntülerini CopyFromScreen ile yeniden alabilir.

### Ne öğrendik?
Geri al, belgenin her adımdan önceki eski kopyasını saklamaya dayanır; bu yüzden "5 adım geri git" aslında doğru kopyayı seçip tek seferde yüklemektir ve sonuç 5 kez Ctrl+Z ile bayt bayt aynı çıkar. Geçmiş panelindeki her satır bir komuttur, çünkü editördeki her düğme `EditorSession`'a komut gönderir; komut kutusuna yazdığın metin ile düğmenin gönderdiği şey aynı şeydir. Yapay zekâ da aynı komutları kullandığı için panelde onun yaptıkları ("dışarıdan değişti") ve senin yaptıkların aynı listede durur. Önce/sonra perdesi de aynı kareyi iki kez çizer: bir kez efektlerle, bir kez efektler atlanarak; çizgi yalnız hangisinin nerede görüneceğini seçer.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G64-b)

**2026-11-20 BM:** ✅ ONAY (koşullu). PNG'ler BM gözüyle: Geçmiş sekmesi okunaklı, komut kutusu "bunu mu demek istediniz: splitAt" ✅; perde Önce/Sonra etiketli ✅; rozet shake yeşil, zoomblur kırmızı 207 ms ✅.
Compositor `SkipEffects` +7 satır kabul (BM: kaydırılmış XML yorumu düzeltildi). Eski "2 sekme" testlerinin 3'e çekilmesi kabul.
BM strict (%TEMP%\bm_check_strict_d2.txt) GEÇERSİZ: ekran KİLİTLİ (LogonUI) + öğrencinin ComfyUI/AI_Hub/Steam yükü (CPU %65) → EditorUi'de 16 gerçek-fare KALDI (perde, Çalıştır, sürükleme), wiggle/heathaze (değişmemiş) hız aşımı.
Fare dışı her şey GEÇTİ. **Açık iş:** kilitsiz + boş makinede EditorUiSandbox ve strict yeniden; perde GL önizlemede denenmeli.
