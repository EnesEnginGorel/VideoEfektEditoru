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
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(BM dolduracak)_
