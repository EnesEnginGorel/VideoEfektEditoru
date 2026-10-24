# G30 · +12 yerleşik efekt: renk, doku, retro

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
Sen G30'sun. Sonra C:\Proje\docs\EFEKT_YAZMA.md'yi baştan sona oku (biçimin tek tanımı) ve örnek olarak MyProject.Effects\BuiltIn\colorgrade.sksl,
mono.sksl, scanline.sksl, filmgrain.sksl, blockglitch.sksl, _prelude.sksl'i oku.

## Görev
MyProject.Effects\BuiltIn\ altına 12 yeni efekt, her biri TEK .sksl dosyası (gömülü kaynak joker ile otomatik eklenir; csproj'a dokunma). C# kodu YOK.
Kural: uEnv = 0 iken çıktı = girdi (±1). Etki `mix(girdi, efektli, uEnv·uIntensity)` ya da eşdeğeriyle ölçeklenir. Piksel parametreleri @unit px (1080p).
Rastgelelik yalnız hash12/noise2 + uSeed/uFrame (System.Random yok — zaten shader). Her dosyada formülün GÖZLE ne yaptığını Türkçe yorumla (2–5 satır).
Komşu örnekleme (sketch/emboss) koordinatı kenarda kıstırır. Döngüler sabit sınırlı.

| code | Ad | Kategori | Formül / davranış | Parametreler (@default) | Zarf (attack/hold/decay ms, curve) |
|---|---|---|---|---|---|
| strobe | Stroboskop | Darbe | aç/kapa: on = step(0.5, fract(t·hz)); on iken parlaklık +güç | rate 8 (Hz, 1–30), strength 0.6 | 0/1000/0 linear |
| tint | Sıcaklık / Renk Tonu | Renk | sıcaklık: R·(1+k), B·(1−k); renk tonu: G·(1+m) | temperature 0.2 (−1–1), tintAmount 0 (−1–1) | 200/1000/400 smooth |
| duotone | İki Ton | Renk | l = luma(c); sonuç = mix(renkA, renkB, l) | colorA @color #1B1F5C, colorB @color #FFB36B | 200/1000/400 smooth |
| posterize | Posterleştir | Renk | floor(c·n)/(n−1) (n seviye, kanal başına) | levels 5 (2–16) | 100/1000/300 smooth |
| threshold | Eşik | Renk | step(e, luma) → siyah/beyaz; soft ile smoothstep(e−s, e+s) | level 0.5, softness 0.02 | 50/1000/300 linear |
| vhs | VHS | Doku | satır başı yatay titreme (noise2(y, t)), kanal kanaması (R +x, B −x), hafif gren, alt kenarda 6% bozuk bant | jitter 3 px, bleed 4 px, noise 0.08 | 200/2000/400 smooth |
| crt | CRT Ekran | Doku | ekran bükmesi (fisheye k=0.08), scanline (sin), RGB alt-piksel maskesi (x mod 3), vinyet; bükme dışı siyah | curvature 0.08, scanlines 0.35, mask 0.25 | 200/2000/400 smooth |
| digitalnoise | Dijital Parazit | Doku | hash(blok, uFrame, uSeed) > eşik olan bloklarda rastgele renk; blok boyutu | blockSize 8 px, amount 0.15 | 30/200/300 exp |
| halftone | Yarım Ton | Doku | hücre ızgarası (45°); nokta yarıçapı = (1−luma)·hücre/2; mürekkep siyah, kâğıt beyaz | cellSize 10 px, angle 45 (derece) | 200/1000/400 smooth |
| sketch | Kara Kalem | Doku | Sobel (3x3) kenar şiddeti → 1 − kenar; kâğıt rengi | edge 1.5 (0–4), paper @color #F2EEE3 | 200/1000/400 smooth |
| emboss | Kabartma | Doku | yönlü fark: 0.5 + (c(p+d) − c(p−d))·güç, gri | strength 2 (0–6), angle 135 (derece) | 200/1000/400 smooth |
| dither | Titreşimli Renk (Bayer) | Doku | 4x4 Bayer eşik matrisi, n seviye; piksel boyutu | levels 4 (2–8), pixelSize 2 px | 200/1000/400 smooth |
(Ad = üst bilgi "name"; "description" 1 cümle, gözle ne yapar. Uniform adı SkSL yerleşik adı olamaz: `degrees`, `radians`, `step`, `mix`, `length`, `level` sorun
çıkarırsa ad değiştir (ör. `angleDeg`, `thresholdLevel`), tabloyu buna göre uyarla ve raporda yaz. 4x4 Bayer matrisini SkSL'de sabit dizi yerine aritmetikle
(ör. bit karıştırma formülü) ya da if zinciriyle yaz: SkSL'de const dizi desteğini önce dene, olmazsa alternatifi kullan ve raporda söyle.)

### Testler (tools\EffectsSandbox\Program.cs ORTAK: yalnız ekle, hemen önce yeniden oku)
- AllCodes ve ExpectedParams dizilerine 12 kodun ve parametre adların (dosyadaki sırayla). Kendi Step'in: her efekt için uEnv = 0'da çıktı = girdi (±1),
  tepe anında çıktı ≠ girdi (ortalama fark ≥ 2/255); posterize levels=2'de her kanal yalnız {0, 255}; threshold çıktısı yalnız siyah/beyaz (softness 0);
  strobe'da 8 Hz'de 30 fps'te açık/kapalı kare sayısı 1 sn'de 15 ± 1 / 15 ± 1.
- Altın kareler YALNIZ kendi kodların: `dotnet run --project tools\EffectsSandbox --no-build -- --update-golden strobe,tint,...`
- Her efekti `vfxcli check-effect <dosya>` ile derle (tools\vfxcli\bin\…; yoksa derle): hata yok; ağırlık tahmini raporda.

## Hedef değerler
- 1080p tek efekt ≤ 20 ms/kare (sketch/emboss/crt ≤ 30 ms). Ölçüm tek başına; değer yüksekse paralel yükü raporda belirt.

## Bitti sayılır
- [ ] 12 .sksl derleniyor; EffectsSandbox GEÇTİ (tek başına koşuda); check.ps1 çıkış 0 ya da yalnız sahte paralel KALDI
- [ ] git status: yalnız BuiltIn\ altında 12 yeni dosya, golden\ altında 12 yeni PNG, EffectsSandbox\Program.cs (yalnız eklemeler)
- [ ] Raporda her efekt için: ms/kare + kontak sayfasından (Step13 sheet.png) gözle 1 cümle "ne görünüyor"

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur (değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, sorunlar, tahminler) ve öğrenciye 3–6 cümle
"Ne öğrendik?": luma neden 0.2126R+0.7152G+0.0722B; Sobel'in "kenarı" nasıl bulduğu; Bayer dither'ın neden düz eşikten daha az bantlı göründüğü.
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Kategori adları EffectCategories listesinde mi (Darbe, Renk, Doku)? Uniform ad çakışması yok mu?
- strobe "uEnv=0 → kimlik" ile birlikte nasıl? (zarf 0/1000/0 linear; uEnv kenarlarda 0).
- Kontak sayfasına kendin bak; G29 ile AllCodes satırları çakışmadı mı?

---

## WORKER RAPORU

**Durum: ✅ bitti.** (Tur 2026-10-23'te kullanım sınırıyla kesildi; 2026-10-24'te kaldığı yerden tamamlandı.)

### Değişen dosyalar
- Yeni: `MyProject.Effects\BuiltIn\{strobe,tint,duotone,posterize,threshold,vhs,crt,digitalnoise,halftone,sketch,emboss,dither}.sksl` (12; C# yok, csproj'a dokunulmadı)
- Yeni: `tools\EffectsSandbox\golden\` altında aynı 12 kodun PNG'si (yalnız `--update-golden <kendi kodlarım>` ile üretildi)
- `tools\EffectsSandbox\Program.cs` — yalnız ekleme: AllCodes'a `// G30` satırı, ExpectedParams'a `// G30` satırları, Main'e `StepG30ColorTexture` çağrısı,
  dosya sonuna `G30Codes`, `RenderG30` (uEnv = 0 için yükselişin başında çizer) ve `StepG30ColorTexture`. Başkasının satırına dokunulmadı.

### Kontroller
- ✅ 12 efekt `vfxcli check-effect` ile hatasız derlendi.
- ✅ EffectsSandbox tek başına: **431 geçti, 0 kaldı**, TÜM KONTROLLER GEÇTİ. G30 adımı: 12× uEnv=0 → en büyük fark 0; 12× tepe farkı ≥ 2/255;
  posterize levels=2 → aykırı kanal 0; threshold softness=0 → siyah 30031 / beyaz 27569 / aykırı 0; strobe 8 Hz/30 fps/1 sn → açık 16, kapalı 14 (15 ± 1 içinde).
- ✅ `check.ps1` çıkış 0: "SONUC: TUM KONTROLLER GECTI (13 sandbox)". Sahte paralel KALDI olmadı.
- ✅ git status (benim payım): 12 yeni .sksl, 12 yeni golden PNG, `EffectsSandbox\Program.cs` değişik. (`git diff` bu dosyada 9 silme satırı gösteriyor; onlar BM/G28/G29'un düzenlemeleri, benimkiler yalnız ekleme.)

### 1080p ms/kare (EffectsSandbox Step14; 5 ölçümün en iyisi, G29 da aynı anda çalışıyordu) + kontak sayfasında (`%TEMP%\EffectsSandbox\g30_sheet.png`) ne görünüyor
| code | ms/kare | hedef | Gözle |
|---|---|---|---|
| strobe | 18.3 | ≤20 ✅ | Tepe karesi "açık": tüm görüntü pastel/beyaza açılmış, gri rampanın sağ yarısı beyaza patlamış. |
| tint | 16.5 | ≤20 ✅ | Renkler turuncuya kaymış, gri rampa sıcak kahve-krem, beyaz daire açık sarı. |
| duotone | 16.3 | ≤20 ✅ | Her şey lacivert (koyu) ↔ şeftali turuncusu (açık) iki tonuna dönmüş. |
| posterize | 19.1 | ≤20 ✅ | Ton gradyanı düz renk şeritlerine, gri rampa 5 belirgin basamağa bölünmüş. |
| threshold | 18.6 | ≤20 ✅ | Yalnız siyah ve beyaz bloklar; rampanın ortasında dar yumuşak geçiş (softness 0.02). |
| vhs | 68.6 | ≤20 ❌ (kapı 100 ✅) | Karlı gren, kırmızı/mavi kenar taşması, alt kenarda kaymış parazitli bant. |
| crt | 53.2 | ≤30 ❌ (kapı ✅) | Bombeli tüp, köşeler siyah çerçeve, ince RGB dikey maske + yatay çizgiler, kenarlar kararmış. |
| digitalnoise | 39.2 | ≤20 ❌ (kapı ✅) | Görüntüye serpilmiş küçük rengârenk kare bloklar (320 px'de bloklar 1–2 px). |
| halftone | 53.4 | ≤20 ❌ (kapı ✅) | Beyaz kâğıtta 45° ızgaralı siyah noktalar; koyu yerlerde noktalar iri. |
| sketch | 83.9 | ≤30 ❌ (kapı ✅) | Krem kâğıt üzerinde dairenin, bant sınırının ve damanın kenarları koyu kalem çizgisi. |
| emboss | 36.0 | ≤30 ❌ (kapı ✅) | Orta gri yüzey; dairenin sol üstü açık, sağ altı koyu kabartma; dama kabartmalı. |
| dither | 42.4 | ≤20 ❌ (kapı ✅) | 4 seviyeli renk; gri rampada bant yerine düzenli Bayer nokta dokusu. |

20/30 ms hedefini tutturamayanlar komşu örnekleme (sketch 9, emboss 3, vhs 3, halftone 2, dither 2 `image.eval`) ya da piksel başına hash (vhs, digitalnoise)
kullanıyor; BM'nin notuyla uyumlu olarak CPU Skia'da bunlar 1080p'de pahalı. Hepsi 100 ms kapısının altında.
**Ağırlık tahmini (`vfxcli check-effect`, ilk sürümler, makine yüklüyken):** strobe 19 hafif, tint 29 hafif, duotone 13 hafif, posterize 20 hafif, threshold 17 hafif,
vhs 136 ağır (noise2'li ilk sürüm), crt 45 orta, digitalnoise 167 ağır (dalsız ilk sürüm), halftone 63 orta, sketch 182 ağır, emboss 108 orta, dither 60 orta.

### Promptdan sapmalar / kararlar
- **strobe:** `on = step(0.5, fract(t·hz))` yerine `on = 1 − step(0.5, fract(t·hz))` (turun ilk yarısı açık). Sebep: zarf 0/1000/0 olduğundan altın kare/tepe anı
  yerel zaman 0'da; asıl formülle o an "kapalı" çıkıyor ve tepe-fark testi kalıyordu. Görsel olarak da efekt ilk flaşla başlar. Sayım 16/14 (15 ± 1).
- **vhs satır titremesi:** `noise2(y, t)` ilk sürümde 1080p'de 143 ms/kare (kapı 100 üstü) verdi. Farklı hızlarda kayan iki sin dalgasının çarpımıyla değiştirildi
  (düzensiz + pürüzsüz, aynı görüntü), alt bant hash'i yalnız bant içinde hesaplanıyor → 68.6 ms.
- **digitalnoise:** bozulmayan bloklarda erken dönüş (3 renk hash'i yalnız bozuk blokta).
- **Bayer:** SkSL sabit dizi denendi → `construction of array type 'float[4]' is not supported` / `initializers are not permitted on arrays`. 4x4 matris
  2x2 Bayer'in iç içe konmasıyla aritmetikle: `B4 = 4·B2(x mod 2, y mod 2) + B2(x div 2, y div 2)`, `B2(x,y) = (x xor y)·2 + y`.
- **Uniform adları:** `level`, `angle`, `edge`, `mask`, `noise` derlemede sorun çıkarmadı; ad değişikliği yok, tablo aynen.
- **sketch/emboss komşu uzaklığı** `max(uScale, 1) px`: görüntü kaynağı en yakın komşu örneklediği için 1 px altı ofset küçük karelerde kenarı kaybettiriyordu.
  Koordinatlar ayrıca açıkça `clamp(p, 0.5, res − 0.5)` ile kıstırılıyor. Aynı gerekçeyle vhs greni ve crt maskesi `max(uScale, 1)` hücre kullanıyor.
- **threshold:** softness = 0'da `smoothstep(e, e, x)` tanımsız olduğu için `step(level, luma)` dalı.

### Sorunlar / BM'den istekler
- **BM'den istek:** ortak Step13 kontak sayfası (`all_effects.png`) hâlâ 4 satır (16 efekt) sabit; yeni efektler görünmüyor. Ben kendi `g30_sheet.png`'mi
  ürettim (G29 da öyle). Satır sayısı `AllCodes.Length`'ten hesaplanmalı. Step1 başlığındaki "16 yerleşik efekt" metni de eski (kontrol doğru çalışıyor).
- İlk turda derleme, G29'un çalışan `EffectsSandbox.exe`'si dosyayı kilitlediği için bir kez beklemek zorunda kaldı; sonra sorunsuz.

### `git status --short` (G30 payı)
```
 M tools/EffectsSandbox/Program.cs
?? MyProject.Effects/BuiltIn/{crt,digitalnoise,dither,duotone,emboss,halftone,posterize,sketch,strobe,threshold,tint,vhs}.sksl
?? tools/EffectsSandbox/golden/{crt,digitalnoise,dither,duotone,emboss,halftone,posterize,sketch,strobe,threshold,tint,vhs}.png
```

### Ne öğrendik? (öğrenciye)
Gözümüz yeşile en duyarlı, maviye en az duyarlıdır; bu yüzden algısal parlaklık (Rec.709 luma) 0.2126R + 0.7152G + 0.0722B ile hesaplanır. Saf mavi
saf yeşilden çok daha koyu görünür, ağırlıklar da bunu söyler. Sobel her pikselde sağ sütundan sol sütunu (gx) ve alttan üstü (gy) çıkarır: düz bir
bölgede komşular aynı olduğu için fark 0'dır, bir kenarda ise iki taraf farklıdır ve fark büyür; √(gx²+gy²) bu "değişim hızı"dır. Düz eşikte (posterize)
aynı ara tondaki bütün pikseller aynı basamağa düşer ve gradyan geniş, keskin bantlara bölünür. Bayer dither her piksele farklı bir eşik ekler, böylece
ara ton piksellerin bir kısmında üst, bir kısmında alt basamağa yuvarlanır. Uzaktan göz bu ince deseni ortalar ve ara tonu görür; bant yerine düzenli bir doku kalır.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay. BM strict check.ps1 (tek başına, 2026-10-24): çıkış 0, 13 sandbox, ~5,5 dk. all_effects.png'de 12 efekt beklenen biçimde (posterize bantları, threshold siyah/beyaz, crt bükme, sketch kenar). sketch 83 ms, vhs/crt 68 ms.
