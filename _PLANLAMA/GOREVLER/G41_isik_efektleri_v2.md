# G41 · Işık efektleri v2 (VFX Factory dersleri) + GPU/CPU tutarlı hash

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga B3 (G41 ‖ G33) |
| Bağımlılık | B2 ✅ (e22aa3d: G54 GPU, G50 eğriler) |
| Boyut | orta |
| Durum | 📝 prompt hazır (öğrenci "başlat" deyince) |
| Model | claude-sonnet-5-5, effort medium (K-034) |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin. Türkçe çalış.
Önce C:\Proje\_PLANLAMA\GOREVLER\_DALGA_B3_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G41'sin. Sonra oku: C:\Proje\CLAUDE.md, docs\EFEKT_YAZMA.md, MyProject.Effects\BuiltIn\{_prelude,flash,lightleak,shockring,sparks,strobe}.sksl,
MyProject.Effects\LinearBlend.cs, tools\EffectsSandbox\Program.cs (hız + altın kare bölümleri), tools\RenderSandbox\Program.G54.cs (GPU/CPU parite tablosu).
Ders kaynağı (yalnız OKU, kod kopyalama; öğrencinin kendi notları): C:\VFX_Referans\_bm_notlar\DOKU_DERSLERI_20261027.md (H5, H10, H11 satırları).

## Neden
Işık efektlerimiz (flaş, ışık sızıntısı, şok halkası, kıvılcım, strobe) "düz beyaz leke" gibi duruyor: renk tek ton, parlak yerler beyaza patlıyor,
toplama sRGB'de yapılıyor. Ayrıca kıvılcım `fract(sin(x)*büyük)` hash'i kullanıyor: GPU ile CPU farklı sonuç veriyor (G54 parite tablosunda "hash: evet"
satırları kapı dışı) ve CPU'da 1080p'de ~104 ms (EffectsSandbox'ta geçici `TemporaryLimitMs { sparks: 115 }` istisnası var).

## Görev
### 1) Prelude'a GPU/CPU tutarlı hash (YALNIZ EKLE)
- `_prelude.sksl`'e yeni `hashI12(float2 p)` (ve gerekiyorsa `hashI11`, `hashI22`) ekle. Mevcut `hash12` / `noise2` gövdelerine DOKUNMA (eski efektlerin altın kareleri onlara bağlı).
- DİKKAT: Skia çalışma zamanı SkSL'i (ES2 düzeyi) çoğu durumda `uint` ve bit işlemlerini (`^ << >> &`) DESTEKLEMEZ. Önce küçük bir denemeyle ölç (CPU ve GPU'da derleniyor mu).
  Desteklenmiyorsa: girdileri tamsayıya yuvarla (`floor`) ve hash'i yalnız **2^24'ün altında kalan tamsayı değerli float aritmetiği** + `mod` ile kur
  (ör. küçük asal çarpanlarla iki tur `mod(a*k1 + b*k2, M)`; her ara sonuç < 16 777 216 olsun ki float tam temsil etsin). `sin`, büyük çarpanlı `fract` YOK.
  Yorumda neden böyle olduğunu (float 24 bit mantis, GPU'da sin hassasiyeti) öğrenciye anlat.
- Test: 1080p'de hash alanının GPU ve CPU görüntüsü BİT EŞİT (fark 0). Bilerek-boz: eski `fract(sin)` hash'i aynı testten düşmeli. Dağılım: 256×256 örnekte ortalama ≈ 0,5 (±0,02), komşu korelasyonu düşük.

### 2) Işık modeli (5 efekt: flash, lightleak, shockring, sparks, strobe)
Her efekt şu ilkelere uysun (formülleri yorumda gözle anlat):
- **Lineer uzayda topla:** renk girdisi sRGB → lineer, ışık lineerde eklenir, sonuç → sRGB (LinearBlend.cs'te yardımcı varsa onu kullan; yoksa prelude'a `toLinear`/`toSrgb` ekle).
- **Yumuşak tavan:** toplam ışık `c / (1 + k·c)` ile sıkıştırılır (k parametre ya da sabit): parlak yerler beyaza "patlamaz", yavaşça doyar.
- **Sıcaklık rampası (H10):** ışığın gri değeri (0..1) çok duraklı bir rampaya gider: koyu kırmızı → turuncu → sarı → beyaz; BEYAZ yalnız çekirdekte. Tek ton × gri DEĞİL.
  `@color` parametresi rampanın "ana tonu"nu kaydırır (geri uyum: varsayılan görünüm bugünküne yakın sıcaklıkta).
- **Değer profili (H5):** düz 1.0 değil, plato + omuz + hale. Hale **iki genişlikli**: dar parlak çekirdek + geniş sönük hale (iki ayrı düşüş, ör. `1/(1+(d/r)^2)` iki farklı r ile).
- **Kıvılcım çizgisi (sparks):** her kıvılcım nokta değil, hız yönünde uzayan kısa çizgi (hareket izi); uç parlak, kuyruk sönük. Hash = yeni `hashI*`. Tohum (`seed`) aynı → aynı kıvılcımlar.
- **Piksel merkezine örnekle (K-039 kuralı):** ızgara/hücre kullanan her hesapta hücre merkezi `(floor(p/b) + 0.5) * b` ile alınır (GPU/CPU sınırda farklı hücre seçmesin).
- Hız: her efekt CPU 1080p ≤ 100 ms (strict). Sparks'ın `TemporaryLimitMs` istisnasını SİL; sözlük boşsa sözlüğü de kaldırabilirsin.
  Örnek/gürültü sayısını CLAUDE.md'deki ölçülere göre seç (image.eval ≈ 15 ms, hash ≈ 15 ms).
- Parametre adları ve aralıkları KORUNUR (eski preset/proje açılır); yeni parametre eklenebilir (varsayılanla). Zarf (`uEnv`) davranışı değişmez.

### 3) Altın kareler ve parite
- BU 5 EFEKTİN altın karelerini güncellemene İZİN VAR (tasarım değişikliği). Önce eski kareyi `%TEMP%\EffectsSandbox\g41_once_<efekt>.png`, yenisini `g41_sonra_<efekt>.png`
  olarak yaz ve yan yana şerit `g41_once_sonra.png` üret (BM ve öğrenci bakacak). Diğer efektlerin altın kareleri DEĞİŞMEZ.
- RenderSandbox Program.G54.cs parite tablosu: bu 5 efekt artık hash istisnası OLMADAN kapıda (yumuşak girdi ≤ 2/255). Yeni `Program.G41.cs`: GPU vs CPU 5 efekt, en büyük fark + ortalama raporu.
- Sıcaklık rampası testi: tepe karede çekirdek pikseli beyaza yakın, halenin dış kenarı turuncu/kırmızı (renk tonu kontrolü); yumuşak tavan testi: ışık toplamı hiçbir kanalda 255'e
  "düz kesilmiş" geniş alan bırakmıyor (bilerek-boz: tavansız sürüm düşmeli).

### 4) Belge
- docs\EFEKT_YAZMA.md'ye (ortak, yalnız ekle) "Işık efektleri" bölümü: lineer toplama, yumuşak tavan, sıcaklık rampası, iki genişlikli hale, `hashI12` (neden sin değil),
  "piksel merkezine örnekle" kuralı. Kısa formül + "gözle ne yapar" cümlesi.
- docs\LISANSLAR.md'ye kod alınmadıysa yalnız "esinlenme: öğrencinin VFX Factory ders notları" satırı.

## Bitti sayılır
- [ ] check.ps1 çıkış 0 (paralel sahte KALDI'ları ayır); `TemporaryLimitMs` sparks istisnası YOK ve sparks ≤ 100 ms
- [ ] hashI12 GPU/CPU bit eşit testi GEÇTİ (+ bilerek-boz)
- [ ] 5 efekt parite kapısında, istisnasız
- [ ] g41_once_sonra.png iki temaya gerek yok (efekt karesi); şerit raporda yolu yazılı
- [ ] Eski preset/proje JSON'ları açılıyor (bu 5 efekti kullanan bir proje ile dene)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur (değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, ölçümler (paralel yükte işaretli),
sorunlar, BM'den istekler) ve öğrenciye 3–6 cümle "Ne öğrendik?": neden lineer toplama, yumuşak tavan formülü gözle ne yapar, neden `sin` hash'i GPU'da kayar.
Öğrencinin gerçek fareyle deneyeceği kısa liste yaz (hangi efekt, hangi ayar, neye bakmalı).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Hash kararı: eski `hash12` bilerek değişmedi (filmgrain/vhs/digitalnoise/heathaze/wiggle… altın kareleri). digitalnoise yumuşak girdide bile ort 9,1/255 fark → G41 sonrası
  ayrı küçük görev: gürültü efektlerini `hashI12`'ye taşı + altın kare güncelle (öğrenci onayıyla).
- SkSL'de uint yoksa 2^24 altı mod hash'in dağılım kalitesine bak (bant/desen görünmesin): worker'ın 256×256 PNG'sine kendin bak.
- Sıcaklık rampası "varsayılan görünüm bugünküne yakın" — öğrenci önce/sonra şeridine bakıp karar verir.
- Strict hız BM'de boş makinede; GpuBench'e bu 5 efekti eklemek gerekirse küçük ek.

---

## WORKER RAPORU
**Durum: ✅ bitti (commit atılmadı). check.ps1 çıkış 0 — 13 sandbox GEÇTİ (son koşu, G33 de çalışırken).**

### Değişen / eklenen dosyalar (G41)
- `MyProject.Effects\BuiltIn\_prelude.sksl` (yalnız EKLENDİ): `imod`, `hashI12`, `hashI11`, `hashI11u`, `lightCeil`, `heatRamp`, `lightProfile`. `hash12`/`noise2` gövdeleri DEĞİŞMEDİ.
- `BuiltIn\{flash,lightleak,shockring,sparks,strobe}.sksl` yeniden yazıldı (parametre adları/aralıkları aynı; strobe'a yeni `color` parametresi, varsayılan beyaz).
- `tools\EffectsSandbox\Program.cs` (TemporaryLimitMs + sözlük SİLİNDİ; Prelude satır-sayısı kontrolü artık sayıyı metinden hesaplar; strobe parametre listesine `color`; `StepG41Light` kaydı), YENİ `Program.G41.cs`, altın kareler: flash, lightleak, shockring, sparks, strobe (YALNIZ bu 5), eski kareler `golden\g41_once\*.png` (şerit kaynağı).
- `tools\RenderSandbox\Program.G54.cs`: YALNIZ `T28_G54` içine 2 satır (`T41_Hash(); T41_Parity();` çağrısı) — sahiplik tablosu "hash istisna listesi" diyordu; hash istisna listesi zaten metin taramasıydı (`hash12`/`noise2` içeren), yeni efektler `hashI*` kullandığı için istisna listesine hiç girmiyor (sparks zaten girmiyordu). YENİ `Program.G41.cs`.
- `docs\EFEKT_YAZMA.md`: §6 tabloya yardımcılar + YENİ §12 "Işık efektleri…" (yalnız ekleme). `docs\LISANSLAR.md`: esinlenme notu.

### Sonuçlar
| Madde | Sonuç |
|---|---|
| hashI12 GPU = CPU, 1080p | ✅ fark **0** (hashI11u de 0). bilerek-boz: eski `fract(sin)` hash'i 3 983 910 kanal değeri farklı → düşüyor ✅. Dağılım: ort 0,5008; komşu korelasyon −0,002/−0,003/−0,002 ✅ |
| SkSL `uint` / `^ << &` | ❌ desteklenmiyor (derleyici: "type 'uint' is not supported", "operator '^' is not allowed") → 2²⁴ altı tam sayı float + `imod` (mod, `x·(1/m)` + iki düzeltme) ile kuruldu |
| 5 efekt GPU/CPU paritesi (yumuşak girdi) | ✅ istisnasız: flash 0, lightleak 1, shockring 1, sparks 1, strobe 1 (en büyük fark /255; tablo: %TEMP%\RenderSandbox\g41_gpu_cpu_fark.txt). Ayrıntılı (xor) girdide de ≤ 1 |
| TemporaryLimitMs sparks istisnası | ✅ silindi; sparks gate karesinde (yerel 20 ms) **~79–96 ms** (paralel yük) ≤ 100 |
| Sıcaklık rampası | ✅ çekirdek en küçük kanal 255; dış kenar (R,G,B)=(88,27,7) turuncu-kırmızı. bilerek-boz: eski tek-ton×gri model düşüyor (çekirdek min kanal 61) |
| Yumuşak tavan (düz beyaza kesilmiş alan) | ✅ 5 efektin hepsi ≤ %30 (flash %~0–22, diğerleri ~0). bilerek-boz: tavansız düz 1.0 ışık %100 → düşüyor |
| Eski preset JSON'ları | ✅ 5 efektin eski (v1) preset'i açılıyor ve çiziyor; RenderSandbox G40 flash keyframe testleri (güç 0,1/0,5/1 → G≈25/127/252) değişmeden geçiyor |
| Önce/sonra şeridi | `%TEMP%\EffectsSandbox\g41_once_sonra.png` (+ `g41_once_<efekt>.png`, `g41_sonra_<efekt>.png`). **Not:** altın kare tepe anının 20–30 ms'inde (320×180) shockring/sparks neredeyse görünmüyor (eski kare de öyle) → şerit en çok flash/lightleak/strobe'da fark gösterir. Efektleri gerçek boyutta görmek için fareyle dene (aşağıdaki liste) |

### Hız ölçümleri (1080p CPU, paralel yükte — BM boş makinede yeniden ölçsün)
flash ~45 ms, strobe ~36, shockring ~53, lightleak ~85–89, sparks 79–96 (gate karesi). **BİLGİ (BM dikkat): sparks zaman ilerleyince yavaşlıyor:** yerel 0,3 sn ≈ 97–120 ms, 0,6 sn ≈ 115–137 ms (halka büyüdükçe erken eleme azalıyor; eski sparks 0,6 sn'de de ~97 ms'ydi). Kapı yalnız yerel 20 ms'de ölçüyor; ama tam-kare sparks'ta strict 100 ms'yi sonraki karelerde aşıyor. GPU'da sorun yok.

### Önemli bulgular / sapmalar (BM okusun)
1. **Sparks'ta `hashI12` kullanılmadı, `hashI11u` (tek zar) + altın oran dizisi (Weyl) kullanıldı.** Neden: bu CPU yolunda uniform'a bağlı hesaplar da her pikselde yapılıyor, `imod` ≈ 19 ms/1080p; 3×`hashI12` sparks'ı 970 ms yaptı. (Ayrıca eski sparks zaten `hash12` kullanmıyordu — metin taraması onu "hash'siz" sayıyordu; "kıvılcım hash'i GPU/CPU'da kayıyor" varsayımı sparks için yanlıştı. Gerçek parite sorunları `inversesqrt` ve `atan`'dı: GPU'da ince çizgi kenarında 54–96/255 fark verdi; `sqrt` + 5. derece kendi atan'ımızla 1/255'e indi.)
2. **CPU hız tuzağı (belgelendi §12):** SkSL fonksiyon PARAMETRESİNE atama (`u = clamp(u,…)`) hızlı yolu bozuyor (5–30× yavaş); ilk `heatRamp` böyle 400–600 ms'ydi.
3. **Sıcaklık rampası** mix zinciri yerine `min((ton²+0.02)·90u⁴, 1)` (kanal başına kendi hızıyla doyma): 3× ucuz. Soluk tonlar (buz mavisi, krem) beyaza erken varıyor → shockring halkası default'ta beyaz çekirdek + mavi kenar, gövde daha beyaz; ister g/ton ayarı BM/öğrenci kararı.
4. **Flash sözleşmesi korundu:** RenderSandbox G40 (Program.G40.cs, benim değil) `flash.strength`'i keyframe ile 0→1 sürüyor ve merkez pikselde "güç = beyaza yaklaşma oranı" bekliyor. İlk tasarım (rampa gücü) bunu bozdu → ışık deseni sabit, ölçek `k = güç·zarf` (kodlu renk × k); merkez gücü doğrusal.
5. Sparks yeni sınırlama: kıvılcım yalnız KENDİ dilimine ait (komşu dilim hesaplanmıyor) + dilim kenarında `4x(1−x)` penceresi → boyut çok büyükse (20 px) küçük yarıçapta kıvılcım dilim genişliğiyle kesilir.
6. `PreludeLineCount == 31` sabit kontrolü prelude büyüdüğü için "metindeki satır sonu sayısı"na çevrildi (EffectsSandbox Program.cs).

### BM'den istekler
- Sparks zamana göre yavaşlama (yukarıda): kabul mü, yoksa HeavyByDesign benzeri bir "tam-kare" sınırı mı? Boş makinede 0,3/0,6 sn ölç.
- G54/G41 hash testi `T28_G54`'e iki satırla bağlandı (Program.G54.cs'te başka değişiklik yok).
- (İsteğe bağlı) gürültü efektlerini `hashI12`'ye taşıma ayrı iş; `imod` ≈ 19 ms/1080p maliyeti yüzünden `noise2` tabanlılar için ucuz bir yol gerekir.

### `git status --short` (benim dosyalarım; G33'ün dosyaları ve _PLANLAMA ayrı)
M MyProject.Effects/BuiltIn/{_prelude,flash,lightleak,shockring,sparks,strobe}.sksl · M docs/EFEKT_YAZMA.md · M docs/LISANSLAR.md · M tools/EffectsSandbox/Program.cs · M tools/EffectsSandbox/golden/{flash,lightleak,shockring,sparks?,strobe}.png · ?? tools/EffectsSandbox/Program.G41.cs · ?? tools/EffectsSandbox/golden/g41_once/ · M tools/RenderSandbox/Program.G54.cs · ?? tools/RenderSandbox/Program.G41.cs

### Ne öğrendik? (öğrenciye)
Işıklar gerçek dünyada toplanır ama ekrandaki sayılar gamma'lı olduğu için doğrudan toplamak orta tonları patlatır: karele (lineere çevir) → topla/screen → karekökle geri kodla. Yumuşak tavan `g/(1+0.5g)` ışığı kesmek yerine kademeli sıkıştırır: küçük değerde değişmez, büyüdükçe 2'ye doyar, bu yüzden "düz beyaz leke" kalmaz. Sıcaklık rampasında her renk kanalı kendi hızıyla doyar: önce kırmızı, sonra yeşil, en son mavi yanar → koyu kırmızı→turuncu→sarı→beyaz; beyaz yalnız çekirdekte. `sin` tabanlı hash'te küçük bir GPU/CPU `sin` farkı büyük çarpanla büyür ve `fract` onu 0–1'e taşıyıp bambaşka sayı yapar; tamsayı değerli float (2²⁴ altı) aritmetiği ise her iki tarafta bit bit aynıdır.

### Gerçek fareyle dene (öğrenci)
- **Flaş:** zaman çizgisine ekle, Güç 0,3 → 0,85 → 1; merkez beyaz, kenar `Renk`'e (varsayılan krem) dönüyor mu? Koyu sahnede ve açık sahnede bak (flaş kareyi siliyor mu aydınlatıyor mu).
- **Işık sızıntısı:** varsayılan; kenarlarda koyu kırmızı → turuncu → sarı; beyaz sadece en parlak köşede olmalı. Güç 1,5'e çıkar: patlamadan doyuyor mu?
- **Şok halkası:** Renk'i turuncu yap: çekirdek beyaz, dış kenar turuncu/kırmızı mı? Kalınlık 18 → 60.
- **Kıvılcımlar:** varsayılan; her kıvılcım başı beyaz, kuyruğu kızıl çizgi mi? Yerçekimi 0 ↔ 1,5 (iz yere doğru eğiliyor mu); Boyut 5 → 15; zaman çizgisinde ilerlet (tohum aynıyken aynı desen). Dışa aktarmada GPU ve CPU görüntüsü aynı olmalı.
- **Strobe:** Hız 8 Hz; yeni `Renk`'i turuncu yap: açık karelerde ışık sıcak mı, kare gözle düz beyaza kesilmeden aydınlanıyor mu?

---

## BAŞMÜHENDİS İNCELEMESİ
BM Oturum 13 (2026-11-04): rapor okundu; BM tek başına strict check.ps1 → **EXIT 0, 13 sandbox** (B3 iki görev birlikte). g41_once_sonra.png bakıldı:
lightleak sıcak rampa + yalnız köşede beyaz ✅, strobe artık düz beyaza kesilmiyor ✅, flash kenarı daha nötr (krem azaldı — öğrenci fareyle karar verir);
shockring/sparks 20 ms karesinde görünmüyor (beklenen). Hash GPU=CPU 0 fark ✅; parite istisnasız ≤1/255 ✅.
**Açık:** sparks boş makinede (strict, tek koşu) yerel 0,02 sn 90,7 / 0,3 sn 109,5 / 0,6 sn 128,3 ms → kapı yalnız ilk karede ölçüyor; sonraki karelerde 100'ü aşıyor.
Öneri G41-b: kapıyı 3 zamanda ölç (en kötüsü ≤100) + sparks'ı ona sığdır (erken eleme/halka sınır kutusu). Öğrenci kararı bekleniyor.
Bekleyen: öğrenci gerçek fare testi (yukarıdaki liste) → commit.
