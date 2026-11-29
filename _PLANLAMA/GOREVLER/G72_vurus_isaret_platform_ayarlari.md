# G72 · Vuruş / sessizlik / platform ayarları + işaret adı (D9-2 parti 1)

| Alan | Değer |
|---|---|
| Faz / Gün | Dalga D9-2 (düzeltme), parti 1 |
| Bağımlılık | D9 ✅ (061c11c) |
| Tahmini boyut | orta (3 madde) |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Önce oku
1. C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D9-2_ORTAK.txt (ortak kurallar + BAĞLAM KURALI + dosya sahipliği). Senin satırın: "G72".
2. C:\Proje\CLAUDE.md (kurallar + tuzaklar).
3. C:\Proje\_PLANLAMA\MOTOR_ARAYUZ_ESLEME.md — yalnız "A5" içindeki addMarker satırı, "A7. Niyet komutları" ve "C" sonundaki liste madde 14, 18, 20.
   (Grep -n ile bölüm başlığını bul, offset/limit ile yalnız o bölümleri oku.)
Aynı anda G73 (MyProject.Video\Analysis, sentetik müzik) çalışıyor; onun dosyalarına dokunma.

## Görev — neden
Vuruş/sessizlik/platform komutlarının motorda olan ayarları editörde sabit (örn. vuruş ofseti hep -40 ms, sessizlik eşiği hep -35 dB).
İşaretlerin adı motorda var ama editörden verilemiyor. Bu üç işi editöre getir. Komut argümanlarını `CommandRegistry*.cs` şemalarından al, tahmin etme.

## A. Vuruş / sessizlik ayarları (liste madde 14) — MyProject.UI\Editor\Beats\
- `BeatDialogs.AskPlace` (her vuruşa efekt koy): "Ofset (ms)" ScrubSlider (varsayılan bugünkü -40; aralık şemadan, yoksa -200…+200),
  "Yalnız vurgulu vuruşlar" ToggleSwitch (`accentsOnly`), "Şiddet vuruş gücüne göre" ToggleSwitch (`intensityByStrength`).
  Önizleme sayısı (`countFor`) bu ayarlarla güncellenmeli. Gönderilen `placeOnBeats` argümanlarına eklenir.
- `BeatDialogs.ConfirmCut` (sessizlikleri kes): "Eşik (dB)", "En kısa sessizlik (ms)", "Pay (ms)" ScrubSlider'ları + "Arkadakileri kaydır (ripple)" ToggleSwitch.
  Bugünkü sabitler (`BeatsToolbar.cs` ~:277, −35 dB / 400 ms / 120 ms) varsayılan olur. Değer değişince kesilecek aralık listesi/özeti yeniden hesaplanır
  (önizleme için zaten kullanılan analiz/plan yolunu kullan; formda hesap yazma — BLL/Engine'deki planlayıcıyı çağır).
- `alignToBeats` (vuruşa hizala): "Kenar: başlangıç / bitiş" SegmentedTabs (`edge`), "En çok kaydırma (ms)" ScrubSlider (`maxShiftMs`).
  Bugün diyalog yoksa küçük bir diyalog aç (AskPlace görünümünü taklit et, aynı NewDialog/Gap yardımcıları).
- Kalan `placeOnBeats pack/effect` (listeden efekt/paket seçme) ve `media`, `minConfidence` bu görevde YOK (BM sonraya bıraktı).

## B. Platform "sığdır" (liste madde 20) — BeatsToolbar.cs
- `_fillItem` (tek onay kutusu, ~:106, :401) → üç seçenek: "Dokunma" / "Doldur (taşan kırpılır)" / "Sığdır (kenarda boşluk)" → `setPlatform fit` none/fill/fit
  (şemadaki adlarla). Menüde radyo davranışı (aynı anda biri seçili), seçim ayarlarda hatırlanıyorsa aynı yerde hatırlanır.

## C. İşaret adı (liste madde 18)
- Motor: `addMarker` `label` alıyor; ad değiştirme komutu yok → `CommandRegistry.cs`'de addMarker'ın yanına **`setMarker {id, label}`** ekle
  (şema + açıklama + geri al/yinele, kendini tanıtan komut kaydı kalıbıyla; boş label = adı kaldır; olmayan id → anlaşılır Türkçe hata + geçerli id'ler).
  docs\PROJE_BICIMI.md, VFXCLI.md, MCP.md'ye yalnız EKLE.
- Arayüz: M (ya da işaret ekle düğmesi) bugünkü gibi adsız ekler (hız bozulmasın). İşarete **çift tık** → küçük ad kutusu (RoundInputBox/diyalog) → `setMarker`.
  Cetvelde işaret çizgisinin yanında ad yazılır (TimelineView.Paint.cs; UiTheme yazı tipi/renk, kısa ad sığmazsa "…" ile kısalt, işaretler üst üste gelirse
  ad çizilmez ya da kısalır — çakışma testi yaz).
- vfxcli/MCP'de komut kaydı otomatik geliyorsa ek iş yok; gelmiyorsa raporda yaz.

## Test
- EngineSandbox `Program.G72.cs`: setMarker (ad ver, değiştir, boşla kaldır, geri al/yinele, olmayan id hatası, eski proje bayt bayt aynı).
- EditorUiSandbox `G72Tests.cs` (GERÇEK fare): AskPlace'te ofset/vurgulu ayarı → belgedeki yerleşimler beklenen anlarda; ConfirmCut'ta eşik değişince özet değişir,
  ripple kapalıyken arkadaki klipler kaymaz; platform Sığdır → klip ölçeği tuvale sığar (Doldur'dan farklı); işarete çift tık → ad → belgede label + cetvelde çizim (PNG).
  Her eylem = tek geri al adımı.
- PNG (koyu + açık): AskPlace yeni satırlarla, ConfirmCut yeni satırlarla, platform menüsü, adlı işaretli cetvel.

## DOKUNMA
- Güvenlik/oturum kodu. _PLANLAMA'da yalnız bu dosyanın "WORKER RAPORU". git commit ATMA. MyProject.Video\Analysis\ (G73'ün).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] EngineSandbox, EditorUiSandbox (kilitsiz ekranda; kilitliyse BİLGİ), TimelineSandbox tek tek → TÜM KONTROLLER GEÇTİ
- [ ] A, B, C için gerçek fare testi + PNG + tek geri al
- [ ] Raporda eşlik satırları (ele alınan her MOTOR_ARAYUZ_ESLEME satırı → arayüz yolu → test)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, "Bitti sayılır" ✅/❌, derleme özeti, `git status --short`,
sorunlar, "Kendi kararım:" satırları, öğrenciye 3–5 cümle "Ne öğrendik?" (özellikle: vuruş ofseti neden genelde eksidir — göz sesi önden bekler).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Sonraya: placeOnBeats pack/effect seçimi + media/minConfidence; madde 10, 13, 19, 21, 22; C26; G68-b; AddPlain shake.*; D7 backlog; G64 rozet strict.

---

## WORKER RAPORU

**Durum:** A, B, C yazıldı; derleme ve testler geçti. **Ekran kilitliydi (LogonUI): gerçek fare testleri ATLANDI — BM kilitsiz koşsun.** Commit atılmadı.

### Yapılanlar
- **A1 "Seçili efekti her vuruşa koy…":** "Ofset (ms)" (varsayılan -40, sınır şemadan -5000…5000), "Yalnız vurgulu vuruşlar", "Şiddet vuruş gücüne göre". Özet sayısı motorun `BeatPlacement.Select` süzgecinden (vurgulu dahil) ve ofset cümlesiyle güncellenir.
- **A2 "Sessiz yerleri kes…":** "Eşik (dB)", "En kısa sessizlik (ms)", "Pay (ms)", "Arkadakileri kaydır (ripple)". Özet/liste `SilenceCutPlanner.Plan` ile arka planda yeniden hesaplanır; sonuç gelene kadar "Kes" kapalı.
- **A3 hizalama:** yeni küçük pencere: "Kenar: Başlangıç / Bitiş" + "En çok kaydırma (ms)".
- **B Platform ▾:** "Dokunma / Doldur (taşan kırpılır) / Sığdır (kenarda boşluk)", tek seçili → `setPlatform fit` none/fill/fit. Seçim önceden de kaydedilmiyordu; oturum içinde hatırlanır.
- **C işaret:** motor `setMarker {id, label}`; M adsız ekler; bayrağa ya da ada çift tık → "İşaret adı" kutusu (Kaydet / İşareti sil / Vazgeç); cetvelde ad, sığmazsa "…", yer yoksa çizilmez (`TimelineView.MarkerLabels()`).

### Değişen dosyalar
- `MyProject.Engine\Commands\CommandRegistry.cs` (setMarker kaydı + gövdesi), `MyProject.Engine\HistoryEntry.cs` (geçmiş etiketi, 2 satır)
- `MyProject.UI\Editor\Beats\BeatDialogs.cs`, `BeatsToolbar.cs`
- `MyProject.UI\Editor\Timeline\TimelineView.Actions.cs`, `.Mouse.cs`, `.Paint.cs`
- `docs\PROJE_BICIMI.md`, `VFXCLI.md`, `MCP.md` (yalnız ekleme)
- YENİ `tools\EngineSandbox\Program.G72.cs`, YENİ `tools\EditorUiSandbox\G72Tests.cs`; iki `Program.cs`'e tek satır
- **Sahiplik dışı (davranış değiştiği için zorunlu):** `tools\TimelineSandbox\Program.cs` (çift tık artık silmiyor, kutu açıyor), `tools\EditorUiSandbox\Program.G46.cs` (hizalama artık pencere açıyor; güncellenmese test modal pencerede asılırdı)

### Bitti sayılır
- ✅ `dotnet build MyProject.sln` → 0 hata
- ✅ EngineSandbox → TÜM KONTROLLER GEÇTİ (1658)
- ✅ TimelineSandbox → TÜM KONTROLLER GEÇTİ (82)
- ⚠ EditorUiSandbox: tam koşu YAPILMADI (kilitli ekran). Yalnız G72 + G46 alt kümesi (geçici bir ortam değişkeni dalıyla; dal kaldırıldı) → 101/101; G72 pencereleri **programla** sürüldü, G46 gerçek menü adımlarını BİLGİ ile atladı
- ⚠ A, B, C: PNG ✅ (`%TEMP%\G72_png\screen_g72_*.png`, koyu + açık; gözle bakıldı) · tek geri al ✅ · **gerçek fare ❌ (kodu yazıldı ama hiç koşmadı) → BM kilitsiz koşsun**
- ✅ Eşlik satırları aşağıda
- check.ps1 koşulmadı (ortak kural).

### Eşlik (MOTOR_ARAYUZ_ESLEME → arayüz yolu → test)
| Satır | Arayüz yolu | Test |
|---|---|---|
| A5 addMarker label | cetvelde işarete/ada çift tık → "İşaret adı" → Kaydet (`setMarker`) | G72Markers, EngineSandbox T_G72 |
| A5 removeMarker (yol değişti) | aynı kutu → "İşareti sil" | G72Markers, TimelineSandbox 7 |
| A7 placeOnBeats accentsOnly, offsetMs, intensityByStrength | ♪ Vuruşlar → Seçili efekti her vuruşa koy… → iki anahtar + "Ofset (ms)" | G72Place |
| A7 alignToBeats edge=end, maxShiftMs | ♪ Vuruşlar → hizala → "Kenar", "En çok kaydırma (ms)" | G72Align |
| A7 cutSilences thresholdDb, minMs, paddingMs, ripple | ♪ Vuruşlar → Sessiz yerleri kes… → üç kaydırıcı + ripple | G72Cut |
| A7 setPlatform fit=fit | Platform ▾ → Sığdır (kenarda boşluk) | G72Platform |

**Ele alınmadı:** placeOnBeats `pack`/`effect` seçimi, `media`, `minConfidence` (görev dışı); alignToBeats `track`, `media`; cutSilences `clip` (promptta yok).
vfxcli/MCP: `setMarker` komut kaydından kendiliğinden görünüyor (`commands` / `list_commands`); ek kod yok.

### Kendi kararım
- Kendi kararım: çift tık eskiden işareti siliyordu; silme kaybolmasın diye kutuya "İşareti sil" konuldu. Ad değişmediyse komut gönderilmez; motorda aynı ad `NoChange` (boş geri al adımı yok). Boşluklar kırpılır.
- Kendi kararım: varsayılan eşikle hiç sessizlik çıkmasa da kesme penceresi açılır ("Kes" kapalı), kullanıcı eşiği ayarlayabilsin (eskiden yalnız durum iletisi).
- Kendi kararım: ofset sınırı görevdeki gibi şemadan (-5000…5000); sürükleme bu yüzden kaba (Shift ile ince ya da tıklayıp yaz). İstenirse -200…200'e daraltılır.
- Kendi kararım: -40 / 120 / 150 varsayılanları arayüzde sabit olarak yinelendi (motordakiler `internal`/gömülü); ofset eşliği testle doğrulanıyor, 120 ve 150 yalnız değer olarak.
- Kendi kararım: Platform ▾'de `ShowCheckMargin = true` — temalı menüde işaret görünmüyordu (güvenli alan anahtarı da dahil).
- Kendi kararım: G72 testi kilidi `LogonUI` süreciyle anlar; kilitsizken gerçek WM_ mesajları, kilitliyken programla sürer.

### Sorunlar / BM için
- Varsayılan dışı eşikte `cutSilences` komutu sessizliği ffmpeg ile arayüz iş parçacığında yeniden tarar (motor davranışı); uzun videoda "Kes"ten sonra kısa donma olabilir. Önizleme arka planda.
- Önceden var olan: Platform ▾'de "Kare (1:1) (1:1)" ve "(4:5) (4:5)" çift yazıyor.
- 6 px'ten yakın iki işarette bayrağa tık belgede ilk olanı seçer; cetvelde adı yazılan diğeri olabilir.
- Çalışma ağacında G73'ün değişiklikleri de var (Analysis, VideoSandbox, SynthMusic, ANALIZ.md, `EngineSandbox\Program.G60.cs`); onlara dokunmadım.

### git status --short (G72'ye ait olanlar)
```
 M MyProject.Engine/Commands/CommandRegistry.cs
 M MyProject.Engine/HistoryEntry.cs
 M MyProject.UI/Editor/Beats/BeatDialogs.cs
 M MyProject.UI/Editor/Beats/BeatsToolbar.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Actions.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Mouse.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Paint.cs
 M docs/MCP.md
 M docs/PROJE_BICIMI.md
 M docs/VFXCLI.md
 M tools/EditorUiSandbox/Program.G46.cs
 M tools/EditorUiSandbox/Program.cs
 M tools/EngineSandbox/Program.cs
 M tools/TimelineSandbox/Program.cs
?? tools/EditorUiSandbox/G72Tests.cs
?? tools/EngineSandbox/Program.G72.cs
```

### Ne öğrendik?
Vuruş ofseti genelde eksidir: bir efektin tepesi başladığı anda değil, yükseliş (attack) süresi kadar sonra gelir; erken başlatınca tepe tam vuruşa oturur. İnsan algısı da simetrik değil: doğada ışık sesten önce ulaştığı için görüntünün biraz önde olması "birlikte" hissedilir, geride kalması hemen göze batar. Sessizlik eşiği desibelle ölçülür; eşiği yükseltmek (-60 → -35) fısıltıyı da "sessiz" saydırır, pay ise kelimenin başının ve sonunun yutulmasını önler. Arayüzde süren bir hesap (ffmpeg taraması) varken eski sonucun düğmesini kapatmak, kullanıcının gördüğünden farklı bir şeyi onaylamasını engeller.

---

## BM İNCELEMESİ (2026-11-29)
- ✅ **ONAY (koşullu)**: gerçek fare testleri hiç koşmadı (ekran kilitli) → öğrenci başındayken kilitsiz EditorUi tam koşusu şart. BM koşusu: derleme 0 hata; EngineSandbox 1658, TimelineSandbox 82 GEÇTİ.
- Sahiplik dışı iki test dosyası (TimelineSandbox çift tık, EditorUi G46 hizalama penceresi) davranış değiştiği için zorunluydu → kabul.
- Çift tık eskiden işareti siliyordu, artık ad kutusu açıyor ("İşareti sil" kutuda) → kabul; öğrenciye söylenecek.
- Parti 2'ye küçük düzeltmeler: (1) Ofset kaydırıcısı -5000…5000 çok kaba → kaydırıcı -300…+300, kutuya yazınca şema sınırı. (2) Platform ▾'de "Kare (1:1) (1:1)" / "(4:5) (4:5)" çift yazı (eski hata). (3) Varsayılan dışı eşikte `cutSilences` sessizliği UI iş parçacığında yeniden tarıyor → önizlemede bulunan planı komuta vermek ya da arka plana almak (motor işi, BM karar).
