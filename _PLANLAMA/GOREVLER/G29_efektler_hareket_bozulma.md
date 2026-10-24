# G29 · +12 yerleşik efekt: hareket, bozulma, bulanıklık

| Alan | Değer |
|---|---|
| Dalga | M2-1 (G26…G34 paralel) |
| Bağımlılık | M1 ✅ |
| Boyut | orta (yalnız .sksl + test satırları) |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
Önce C:\Proje\_PLANLAMA\GOREVLER\_M2_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G29'sun. Sonra C:\Proje\docs\EFEKT_YAZMA.md'yi baştan sona oku (biçimin tek tanımı) ve örnek olarak MyProject.Effects\BuiltIn\shake.sksl,
wave.sksl, zoompunch.sksl, _prelude.sksl'i oku.

## Görev
MyProject.Effects\BuiltIn\ altına 12 yeni efekt, her biri TEK .sksl dosyası (gömülü kaynak joker ile otomatik eklenir; csproj'a dokunma). C# kodu YOK.
Kural: uEnv = 0 iken çıktı = girdi (bayt eşit ya da ±1). Etki `… · uEnv · uIntensity` ile ölçeklenir. Piksel cinsinden parametreler @unit px (1080p pikseli).
Rastgelelik yalnız hash12/noise2 + uSeed/uFrame. Her dosyada formülün GÖZLE ne yaptığını Türkçe yorumla (öğrenci öğreniyor; 2–5 satır).
Kenar dışı örnekleme: koordinatı [0, uResolution−1]'e kıstır (siyah kenar olmasın) — ayna (mirror) hariç.
Döngüler sabit sınırlı (SkSL kuralı); blur'larda örnek sayısı ≤ 16.

| code | Ad | Kategori | Formül / davranış | Parametreler (@default) | Zarf (attack/hold/decay ms, curve) |
|---|---|---|---|---|---|
| rotshake | Dönme Sarsıntısı | Darbe | p = c + rot(θ·sin(2π f t)·uEnv)·(p−c) | angle 4 (derece, 0–20), frequency 14 (Hz) | 30/0/350 exp |
| bounce | Kamera Sekmesi | Darbe | yalnız y: ofset = A·sin(2π f t)·e^(−k t) (sönümlü yay) | amplitude 40 px, frequency 6, damping 6 | 20/0/600 exp |
| squash | Ezilme-Uzama | Darbe | x ölçek s, y ölçek 1/s (hacim korunur), s = 1 + k·uEnv | amount 0.15 (−0.4–0.4), cx 0.5, cy 0.5 | 30/0/300 bounce |
| zoomblur | Zoom Bulanıklığı | Darbe | merkeze doğru 12 örnek ortalaması, örnek i: c + (p−c)·(1 − i/11·s·uEnv) | strength 0.12, cx 0.5, cy 0.5 | 30/0/400 exp |
| wiggle | El Kamerası | Bozulma | düşük frekanslı noise2(t·hız, seed) ile x/y kayma + çok küçük dönme | amplitude 10 px, speed 1.2, rotation 0.6 (derece) | 200/2000/400 smooth |
| ripple | Su Halkası | Bozulma | r = |p−c|; p += yön·A·sin(r/λ − ω t)·e^(−r/R) | amplitude 8 px, wavelength 28 px, speed 6, cx 0.5, cy 0.5 | 100/600/600 smooth |
| swirl | Girdap | Bozulma | açı += güç·(1 − r/R)² (r < R) | strength 2.5 (radyan), radius 0.45 (kısa kenar oranı), cx 0.5, cy 0.5 | 200/400/400 smooth |
| bulge | Şişirme / Sıkıştırma | Bozulma | r' = R·(r/R)^k, k = 1 − amount·uEnv (amount>0 şişir, <0 sık) | amount 0.5 (−0.9–0.9), radius 0.4, cx, cy | 60/200/300 smooth |
| fisheye | Balık Gözü | Bozulma | r' = r·(1 + k·r²), r normalize (kısa kenar) | k 0.35 (−0.8–0.8) | 100/800/300 smooth |
| heathaze | Sıcak Hava | Bozulma | ofset = A·(noise2(p/ölçek + (0, t·hız)) − 0.5) yalnız x'te güçlü, y'de yarısı | amplitude 4 px, scale 60 px, speed 2 | 300/1500/500 smooth |
| mirror | Ayna | Bozulma | eksen x (ya da y): p.x = |p.x − c| + c; uEnv < 0.5 iken etki yok, ≥ 0.5 iken tam (ayna yumuşak geçmez — dokümante et) | axis 0 (0 dikey eksen, 1 yatay; @min 0 @max 1, step mantığı), position 0.5 | 0/1000/0 linear |
| motionblur | Yön Bulanıklığı | Bozulma | açı θ yönünde 12 örnek ortalaması, uzunluk L·uEnv | length 40 px, angle 0 (derece) | 30/100/300 exp |
(Ad kolonu üst bilgideki "name"; açıklama "description" 1 cümle, gözle ne yapar. Uniform adları SkSL yerleşik adı olamaz: `degrees`, `radians`, `length` gibi
adları parametre adı YAPMA — ör. motionblur'da `blurLength`, rotshake'te `angleDeg` kullan ve tabloyu buna göre uyarla; raporda yaz.)

### Testler (tools\EffectsSandbox\Program.cs ORTAK: yalnız ekle, hemen önce yeniden oku)
- AllCodes ve ExpectedParams dizilerine 12 kodun ve parametre adların (dosyadaki sırayla). Mevcut genel kontroller (yükleme, kategori IsKnown, altın kare,
  kontak sayfası) böylece seni de kapsar; kendi Step'in: her 12 efekt için uEnv = 0'da çıktı = girdi (±1), tepe anında çıktı ≠ girdi (ortalama fark ≥ 2/255).
- Altın kareler YALNIZ kendi kodların: `dotnet run --project tools\EffectsSandbox --no-build -- --update-golden rotshake,bounce,...`
- Her efekti `tools\vfxcli\bin\...\vfxcli.exe check-effect <dosya>` ile derle (yoksa vfxcli'yi derle): hata yok; ağırlık tahmini raporda.

## Hedef değerler
- 1080p tek efekt ≤ 20 ms/kare (zoomblur/motionblur 12 örnek ≤ 35 ms). Ölçüm tek başına (paralel yük yanıltır: değer yüksekse yükü raporda belirt).

## Bitti sayılır
- [ ] 12 .sksl derleniyor; EffectsSandbox GEÇTİ (tek başına koşuda); check.ps1 çıkış 0 ya da yalnız sahte paralel KALDI
- [ ] git status: yalnız BuiltIn\ altında 12 yeni dosya, golden\ altında 12 yeni PNG, EffectsSandbox\Program.cs (yalnız eklemeler)
- [ ] Raporda her efekt için: ms/kare, kontak sayfasından (Step13 sheet.png) gözle 1 cümle "ne görünüyor"

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur (değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, sorunlar, tahminler) ve öğrenciye 3–6 cümle
"Ne öğrendik?": bükme efektleri neden "rengi değil koordinatı" değiştirir; swirl ve fisheye formülünü bir örnek pikselle anlat.
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- uEnv=0 kimliği gerçekten test ediliyor mu? Kenar kıstırma var mı?
- Yerleşik adlarla çakışan uniform yok mu? 16 eski altın kare değişmedi mi?
- Kontak sayfasına kendin bak.

---

## WORKER RAPORU

### Değişen dosyalar
- Yeni: `MyProject.Effects\BuiltIn\{rotshake,bounce,squash,zoomblur,wiggle,ripple,swirl,bulge,fisheye,heathaze,mirror,motionblur}.sksl` (12)
- Yeni: `tools\EffectsSandbox\golden\<aynı 12 kod>.png` (yalnız `--update-golden rotshake,…,motionblur` ile)
- Ortak: `tools\EffectsSandbox\Program.cs` — yalnız ekleme: AllCodes'a G29 satırı, ExpectedParams'a G29 satırları, `Step("G29…", StepG29Motion)` çağrısı,
  dosya sonuna `G29Codes` + `StepG29Motion()` (her 12 efekt için uEnv=0 → çıktı = girdi ≤1, tepe anında ort. fark ≥ 2.0, `%TEMP%\EffectsSandbox\g29_sheet.png`).
  uEnv=0 testi zarfı 100/0/100 linear'a çevirip yerel zaman 0'da çizer: shader gerçekten çalışır ama uEnv tam 0 (mirror'ın varsayılan zarfı 0 ms yükselişli olduğu için gerekli).

### Durum
- ✅ 12 .sksl derleniyor (`vfxcli check-effect` hepsi `"ok": true`)
- ✅ EffectsSandbox tek başına: **Geçen 431, kalan 0, TÜM KONTROLLER GEÇTİ** (G28/G30 efektleri dahil 44 efekt)
- ✅ check.ps1 çıkış 0 — `SONUC: TUM KONTROLLER GECTI (13 sandbox)`
- ⚠️ Hız: 20 ms hedefi çoğunda tutmadı, bulanıklıklar 100 ms kapısını aşıyor (aşağıda). Strict olmayan koşuda yalnız uyarı.

### Tablodan sapmalar (tümü bilinçli)
| Efekt | Sapma | Neden |
|---|---|---|
| rotshake | parametre `angleDeg` (angle değil) | prompttaki adlandırma |
| motionblur | parametre `blurLength`; çizgi pikselin iki yanına ortalı (−L/2…+L/2) | `length` yerleşik ad; ortalanınca görüntü kaymaz |
| ripple | `amplitude` varsayılanı **8 → 16 px**; sönüm yarıçapı R = kısa kenar (formülde R tanımsızdı) | 8 px'te altın karede ort. fark 0.07 (Step12 "> 2.0" KALDI); 16 → 2.65. `wavelength` formüldeki gibi `r/λ` (iki halka arası ≈ 6.3·λ): etiketi "Dalga Ölçeği (px)", @desc'te yazılı |
| heathaze | `amplitude` varsayılanı **4 → 14 px**; tek noise2 (x'te n, y'de n/2); (n−0.5)·2 ile genlik = en büyük kayma | 4 px'te ort. fark 0.12 → KALDI; 14 → 2.30. İkinci noise2 hızı ~2 katına çıkarıyordu (152 → 88 ms) |
| wiggle | noise2 yerine **zamanda 1B değer gürültüsü** (2 × hash12 + smoothstep; 3 eksen tek hash'ten `fract(h·{1, 37.17, 91.31})`) + shake gibi hafif büyütme | değer karede her pikselde aynı, 3 × noise2 1080p'de 245 ms'ydi → 80 ms. Hâlâ yalnız hash12 + uSeed |
| bulge | shader'da kaynak uzaklığı `R·(r/R)^(1/k)` (k = 1 − amount·uEnv, [0.1, 1.9]'a kıstırıldı) | tablodaki r' ileri eşleme; ters eşlemede üs 1/k olur, böylece amount > 0 = şişir (tabloyla aynı his) |
| fisheye | r = \|p−c\| / kısa kenar (yarısı değil) | yarısıyla köşede çarpan 2.5 olup kenarlar tamamen kenar pikseline yayılıyordu |
| tüm bükmeler | kıstırma `[0.5, uResolution−0.5]` (`[0, res−1]` değil) | piksel merkezleri: uEnv=0'da örnek tam kendi pikseline düşer (bayt eşit) |

### 1080p hız (EffectsSandbox Step14, tek başına koşu, ölçümde CPU yükü ~%5) + kontak sayfası (`g29_sheet.png`) gözlemi
| Efekt | ms/kare | Kontak sayfasında ne görünüyor |
|---|---|---|
| rotshake | 28.4 | Görüntü hafif sağa yatmış; gri/renk sınırı eğik çizgi. |
| bounce | 19.7 | Görüntü birkaç piksel aşağı inmiş; renk/gri sınırı ve daire aşağıda. |
| squash | 15.2 | Daire yatay elips olmuş, dama kareleri yana genişlemiş. |
| zoomblur | **194.5** | Daire ve dama merkezden dışa ışınsal izlerle bulanık, merkez net. |
| wiggle | 80.3 | Görüntü hafif kaymış ve çok az dönmüş (sınır çizgisi hafif eğik). |
| ripple | 29.7 | Dama ve sınır çizgisinde merkezden halka şeklinde ince dalgalanma. |
| swirl | 32.1 | Ortada güçlü girdap: gri/renk sınırı dairenin etrafında S gibi kıvrılmış. |
| bulge | 34.8 | Beyaz daire büyüteç altındaymış gibi ~1.5 kat büyümüş, dışı değişmemiş. |
| fisheye | 20.1 | Kenarlar içe sıkışmış: sağ alttaki dama fıçı gibi bükülmüş. |
| heathaze | 88.6 | Dairenin kenarı ve renk/gri sınırı tırtıklı, titreşen görünümlü. |
| mirror | 19.6 | Sol yarı sağ yarının aynası: dama hem solda hem sağda, renkler simetrik. |
| motionblur | **183.4** | Dama ve daire kenarları yatay olarak bulanık, dikey kenarlar net. |

- vfxcli ağırlık tahmini (boş makine): rotshake 28, bounce 19, squash 15, fisheye 20, mirror 20, ripple 28–57, swirl 33, bulge 37 ("hafif");
  zoomblur 184, motionblur 187, heathaze ~90–150, wiggle ~70–160 ("ağır"; yüklü makinede çok oynadı).
- **Bulanıklıklar 100 ms kapısını aşıyor (VFX_PERF_STRICT=1'de KALDI olur).** Ölçüm: CPU Skia'da bir `image.eval` 1080p'de ≈ 15 ms;
  12 örnek ≈ 180 ms, 8 örnek ≈ 128, 6 örnek ≈ 94 ms (zoomblur varyantlarıyla ölçüldü). Kıstırmayı kaldırmak kazandırmıyor (180 ms).
  Spec 12 örnek dediği için 12'de bıraktım. **BM'den karar:** (a) 6 örneğe in (kapıyı kıl payı geçer, 40 px izde 6 "hayalet" kopya görünür),
  (b) 12'de kal ve bu iki efekti hız kapısından muaf tut, (c) motor tarafında önizleme için düşük çözünürlükte çiz.
- noise2 1080p'de ≈ 60 ms, hash12 ≈ 15 ms: 20 ms hedefi gürültülü efektlerde (wiggle, heathaze) bu yolla tutmuyor; uniform'a bağlı ifadeler
  (wiggle'ın kayması) CPU'da hesaplanıp uniform verilebilseydi wiggle ≈ shake (20 ms) olurdu — bu bir motor/efekt biçimi kararı, yapmadım.

### Sorunlar / notlar
- Görüntü örneklemesi en yakın komşu (`ToShader` varsayılanı): küçük alt-piksel bükmeler kenarlarda basamaklı görünür, 1 px'ten küçük kaymalar hiç görünmez
  (ripple/heathaze varsayılanlarının büyütülme sebebi). Çift doğrusal örnekleme motor kararı (EffectChain/CompiledEffect G28'in dosyası).
- Paralel koşuda bir ara Program.cs'i G30 da düzenledi; satırlarımız ayrı, çakışma olmadı.
- `git status --short` (yalnız benimkiler): `M tools/EffectsSandbox/Program.cs`, `?? MyProject.Effects/BuiltIn/` altında 12 .sksl, `?? tools/EffectsSandbox/golden/` altında 12 .png.

### Ne öğrendik?
Bükme efektleri rengi değiştirmez; her piksel "rengimi nereden alayım?" diye sorar ve başka bir koordinattan `image.eval` yapar. Renkler aynı kalır, yalnız yerleri değişir;
bu yüzden düz çizgiler kıvrılır ama hiçbir renk "yeni" değildir. **Swirl** örneği: merkez (960, 540), R = 486 px, güç 2.5. Merkezden 243 px sağdaki piksel için
r/R = 0.5, açı = 2.5 · (1 − 0.5)² = 0.625 radyan (≈ 36°): bu piksel rengini merkez etrafında 36° döndürülmüş noktadan alır; 50 px'teki piksel ≈ 115°,
486 px'teki ise 0° döner — içi çok, dışı az döndüğü için spiral oluşur. **Fisheye** örneği: k = 0.35, kısa kenar 1080; merkezden 540 px uzaktaki piksel için
r = 0.5, çarpan 1 + 0.35 · 0.25 = 1.0875 → rengini 587 px uzaktan alır; 108 px'teki piksel için çarpan 1.0035 (neredeyse değişmez). Kenarlar daha uzaktan
örneklendiği için oradaki içerik sıkışır, orta öne fırlamış görünür: balık gözü.

### G29-b
- `EffectsSandbox\Program.cs` Step14: `HeavyByDesign = { "zoomblur", "motionblur" }` → sınır 250 ms, diğerleri 100 ms (Türkçe gerekçe yorumu yanında); uyarı/kontrol metinleri sınırı gösteriyor.
- `VFX_PERF_STRICT=1` ile tek başına: **Geçen 431, kalan 0, TÜM KONTROLLER GEÇTİ** — zoomblur 188.1 ms (≤ 250), motionblur 179.2 ms (≤ 250); 100 ms'yi aşan başka efekt yok (en yavaşlar heathaze 88, sparks 88, sketch 83, wiggle 80).
- `description`'a not eklenmedi: `vfxcli check-effect` ikisi için de `"weight": "ağır"` (≈ 184/187 ms) gösteriyor; prompttaki "yeterli" koşulu.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay (G29-b ile). BM strict check.ps1 (tek başına, 2026-10-24): çıkış 0, 13 sandbox, ~5,5 dk. all_effects.png'de 12 efekt beklenen biçimde. G29-b: zoomblur/motionblur 12 örnek kalır, strict sınırı 250 ms (HeavyByDesign). Uyarı: heathaze strict koşuda 97 ms (100 kapısına çok yakın, yükte sahte KALDI verebilir) → izle.
