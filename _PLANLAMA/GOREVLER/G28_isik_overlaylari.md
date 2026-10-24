# G28 · Işık overlay'leri: blend add/screen/multiply + 4 ışık efekti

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
Sen G28'sin. Ayrıca C:\Proje\docs\EFEKT_YAZMA.md'yi baştan sona oku (efekt biçiminin tek tanımı; sen güncelleyeceksin).

## Görev
Bugün her efekt `blend: "normal"`: efekt kareyi DEĞİŞTİRİR. Işık efektleri (flaş halkası, ışık sızıntısı, kıvılcım) ise kareyi bozmaz, üstüne ışık EKLER.
Profesyonel overlay paketleri gibi (K-011): efekt SİYAH zeminde ışık üretir, motor bunu kareye karışım moduyla bindirir. Alfa yok.

### 1) Motor (MyProject.Effects — sen sahibisin; Glsl\ klasörü hariç)
- EffectDescriptor: KnownBlends = normal, add, screen, multiply. Hata metnini güncelle (geçerli değerler listesi).
- EffectChain.ApplyOne: blend != normal ise: çıktıya önce girdiyi koy (Src), sonra efekt shader'ını şu SKBlendMode ile çiz:
  add → Plus, screen → Screen, multiply → Multiply; opaklık = Mix (paint alfası). normal yolu BAYT BAYT aynı kalmalı (mevcut altın kareler değişmez).
  Shader yine `image`'ı alır (ör. parlak yerden ışık üretmek isteyen efekt için), ama çoğu overlay onu kullanmaz.
- Formül (öğrenci için yorumla): add: sonuç = kare + ışık (parlaklık toplanır, beyaza doyar → "patlama" hissi);
  screen: sonuç = 1 − (1−kare)(1−ışık) (asla 1'i aşmaz, yumuşak → ışık sızıntısı); multiply: sonuç = kare·renk (yalnız karartır → gölge/renk filtresi).
  Not: Skia Premul BGRA üzerinde çalışır; kareler opak olduğundan premul = düz renk. Belirlenimlilik bozulmamalı.
- ThumbnailRenderer/EffectTrial/Renderer EffectChain'i kullanıyor: başka yere dokunman gerekmemeli; gerekiyorsa raporda "BM'den istek".

### 2) 4 yerleşik ışık efekti (MyProject.Effects\BuiltIn\, kategori "Işık", her biri tek .sksl, EFEKT_YAZMA biçiminde, parametreler @label/@min/@max/@default/@desc)
Hepsi siyah zeminde ışık döndürür (image'ı kullanmaz), çıktı = ışık · uEnv · uIntensity; uEnv = 0 iken çıktı siyah → kare değişmez.
- lightleak (screen): 2–3 düşük frekanslı noise2 lekesi, yavaş kayar (hız @default 0.15 ekran/sn), renk @color @default #FF8A3D ve ikinci renk #FFD36B,
  kenarlardan girer (merkezde zayıf: 1 − smoothstep(0.2, 0.9, kenar uzaklığı)). Zarf: attack 300, hold 1200, decay 800, smooth.
- shockring (add): merkez (cx, cy 0–1, @default 0.5) etrafında büyüyen halka: r(t) = rMax·uProgress^0.6 (rMax @default 0.6 kısa kenarın oranı),
  kalınlık w @default 18 @unit px, parlaklık = exp(−((d−r)/w)²); dışa doğru söner (1−uProgress). Renk #BFE6FF. Zarf: attack 30, hold 0, decay 500, exp.
- speedlines (add): merkezden radyal ince çizgiler; açı dilimleri N @default 90; her dilim hash(dilim, floor(uFrame/2), uSeed) > eşik ise çizgi; çizgi iç yarıçapı
  @default 0.35 (merkez boş kalır), kalınlık açısal; renk beyaz. Zarf: attack 40, hold 300, decay 300, linear.
- sparks (add): belirlenimli parçacık patlaması (simülasyon YOK, formül): i = 0..47 (sabit sınırlı for), açı/hız = hash(i, uSeed); konum = merkez + yön·hız·t − yerçekimi·t²
  (g @default 0.6 ekran/sn²); her kıvılcım küçük parlak nokta (exp(−d²/σ²)), ömür sonuna doğru söner. Renk #FFC04A. Zarf: attack 20, hold 0, decay 700, exp.
- Her biri için formülün GÖZLE ne yaptığını dosyada yorumla (öğrenci öğreniyor). 1080p tek efekt ≤ 25 ms/kare (vfxcli check-effect ağırlık tahminine bak; sparks
  48 döngü için ≤ 35 ms kabul).
- tools\EffectsSandbox\Program.cs (ORTAK: yalnız ekle, hemen önce yeniden oku): AllCodes ve ExpectedParams'a 4 kodun; kendi Step'in: (a) blend add/screen/multiply
  matematiği — düz renk kare (0.25) + düz renk ışık (0.5) → add 0.75, screen 0.625, multiply 0.125 (±1/255); (b) uEnv=0'da 4 ışık efekti girdiyi değiştirmiyor
  (bayt eşit); (c) normal blend'li mevcut 16 altın kare aynen geçiyor. Altın kareler: `--update-golden lightleak,shockring,speedlines,sparks`.
- MyProject.UI\Effects\EffectTemplates.cs: "Işık (add)" şablonu ekle (siyah zeminde yumuşak daire, blend add), mevcut şablonlar aynı.

### 3) docs\EFEKT_YAZMA.md (sen sahibisin)
- §3 blend satırı: normal/add/screen/multiply, ne zaman hangisi, "overlay efekti image'ı kullanmak zorunda değil, siyah = etkisiz"; kısa örnek; §10 LLM kontrol
  listesine "ışık efekti → add/screen, uEnv=0'da siyah" maddesi; §11 yerleşik efekt tablosuna 4 yeni satır. (G29/G30'un efektleri tabloya BM tarafından eklenecek;
  sen yalnız kendi 4'ünü ekle.)

## Bitti sayılır
- [ ] check.ps1 çıkış 0 (paralel sahte KALDI'ları ayır); 16 eski altın kare değişmedi (git status'ta golden\ altında yalnız 4 yeni PNG)
- [ ] Blend matematiği testi GEÇTİ; uEnv=0 kimlik testi GEÇTİ
- [ ] 4 efektin 1080p ms/kare değerleri raporda (tek başına ölçülmüş)
- [ ] Kontak sayfası (EffectsSandbox Step13 çıktısı) 4 efekti tepe anında gösteriyor: raporda PNG yolu; ışık beyaza tümden doymuyor (orta piksel < 250 hedef karede)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur (değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, sorunlar, tahminler, BM'den istekler) ve
öğrenciye 3–6 cümle "Ne öğrendik?": add ile screen farkı formülle ve gözle; neden siyah zemin alfadan sağlam.
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- normal yolu bayt bayt aynı mı (16 altın kare git diff'te değişmemeli)?
- Mix < 1 ile add yolu doğru mu (alfa paint'te)? ThumbnailRenderer'da ışık efekti kartı siyah zemin değil video üstünde mi görünüyor (doğrusu: video üstünde)?
- EFEKT_YAZMA §11'e G29/G30 efektlerini BM ekleyecek.

---

## WORKER RAPORU

**Durum:** bitti. `check.ps1` çıkış 0 verdi (13 sandbox, "TUM KONTROLLER GECTI"). Tek açık konu: 1080p hız hedefleri (≤ 25 ms, sparks için ≤ 35 ms) tutmadı, ayrıntısı aşağıda.

### Değişen / yeni dosyalar (yalnız G28'inkiler)
- `MyProject.Effects\EffectDescriptor.cs`: KnownBlends = normal, add, screen, multiply. Hata metni geçerli değerleri ve ne işe yaradıklarını listeliyor.
- `MyProject.Effects\EffectChain.cs`: ApplyOne'da blend ≠ normal ise önce girdi çiziliyor (DrawImage), sonra shader Plus/Screen/Multiply ile bindiriliyor. Boya alfası = Mix. Formüller Türkçe yorumlu. normal yolu hiç değişmedi.
- `MyProject.Effects\BuiltIn\{lightleak,shockring,speedlines,sparks}.sksl` (yeni, kategori Işık).
- `MyProject.UI\Effects\EffectTemplates.cs`: `NewLightEffectText(existingCodes)` ve "Işık (add)" şablonu eklendi (kod `benim_isigim`, siyah zeminde yumuşak daire). Mevcut şablon ve metotlar aynı. Şablon vfxcli check-effect ile derlendi (20 ms).
- `docs\EFEKT_YAZMA.md`: §3'te blend satırı ve yeni "Karışım modu" alt bölümü var (formül tablosu, ne zaman hangisi, "image'ı kullanmak zorunda değil, siyah = etkisiz", örnek). §7 kural 2'ye altın oran dizisi notu, §10'a ışık maddesi (rastgelelik satırı da güncellendi), §11'e 4 satır eklendi.
- `tools\EffectsSandbox\Program.cs` (ortak): AllCodes ve ExpectedParams'a 4 kod, yeni `Step15LightOverlays`. Ayrıca **3 mevcut yerde zorunlu küçük değişiklik** yaptım (aşağıda).
- `tools\EffectsSandbox\golden\{lightleak,shockring,speedlines,sparks}.png` (yeni). Eski altın karelerin hiçbiri değişmedi (`git status`'ta golden\ altında ` M` yok).

### Ortak dosyada mevcut satıra dokunduğum yerler (gerekçeli)
1. Step2: "blend \"add\" (henüz yok) → hata" testi artık yanlış sonuç verirdi. Yerine "overlay" (bilinmeyen değer) → hata + geçerli değerler listeleniyor testi koydum; add/screen/multiply'ın kabul edildiğini sınayan test de ekledim.
2. Step12 (b) "tepe anında ort. mutlak fark > 2" artık yalnız blend = normal efektlere uygulanıyor. Overlay'ler küçük bir bölgeye ışık ekliyor. Altın görüntünün ortasındaki beyaz dairede `add` görünmüyor: shockring tepe anında tamamen o dairenin içinde kalıyor. Overlay'lerin görünürlüğü Step15'te koyu karede ölçülüyor.
3. Step13 kontak sayfası sabit 4 satırdı (16 efekt); 44 efektle taşıyordu. Satır sayısı artık `AllCodes.Length`'ten hesaplanıyor.

### Kontroller ✅/❌
- ✅ check.ps1 çıkış 0; EffectsSandbox tek başına 431 geçti, 0 kaldı.
- ✅ Blend matematiği (0.25 kare + 0.5 ışık): add 192/255 = 0.753, screen 160/255 = 0.627, multiply 32/255 = 0.125 (hepsi ±1/255). Mix 0.5 ile de doğru (128 / 112 / 48), sonuç düz ve opak.
- ✅ uEnv = 0 (zarf(0) = 0, efektin yerel 0. anı): 4 efektte çıktı girdiyle **bayt bayt** aynı (altın ve gri karede). uIntensity = 0 testinde de fark 0.
- ✅ Normal blend'li altın karelerin hepsi geçiyor (Step11 + Step15'te 40/40: eski 16 + G29/G30'un 24'ü).
- ✅ Işık yalnız ekliyor, hiçbir piksel kararmıyor. Beyaza doymuyor: gri (128) karede tepe anı medyanı lightleak 134, shockring 128, speedlines 128, sparks 128 (hepsi < 250); ≥ 250 olan piksel oranı en çok %2.55. Orta piksel: sparks 183 (tepe anında kıvılcımlar merkezde toplu), diğerleri 128.
- ✅ Belirlenimlilik: sparks aynı an + tohumda aynı SHA veriyor. speedlines'ta kare 10 = kare 11, kare 12 farklı (floor(uFrame/2)).
- ✅ Kontak sayfaları: `%TEMP%\EffectsSandbox\all_effects.png` (Step13, 44 efekt) ve **`%TEMP%\EffectsSandbox\light_effects.png`** (Step15: 4 ışık × {altın görüntüde tepe, koyu karede tepe, koyu karede ömrün %35'i}). Not: altın görüntüde shockring ve sparks tepe anında beyaz dairenin içinde kaldığı için görünmüyor; koyu satırlarda açıkça görünüyor.
- ❌ **1080p hız (EffectsSandbox Step14, efekt tek başına, boş makine, 5 × 15 karenin en iyisi):** lightleak 60.6, shockring 36.8, speedlines 66.8, sparks 89.4 ms/kare. Hedef ≤ 25 ms (sparks ≤ 35) tutmadı. Hepsi 100 ms'lik strict kapının altında.

### Hız: ne yaptım, hedef neden tutmadı
Skia'nın CPU'daki SkSL yolunda (raster pipeline) 1080p'de her basit işlem ~1–1.5 ms ekliyor. Ölçümlerim: boş shader 5 ms, tek hash12 ~12–15 ms, noise2 ~64 ms, pow ~8 ms. Overlay ayrıca girdiyi önce kopyaladığı için ~5–10 ms daha harcıyor. M1'in kendi efektleri de 13–48 ms arası (vignette 28, filmgrain 38).
- sparks: ilk sürüm (48 tur, her turda 3 hash12 + cos/sin + exp) **~2950 ms/kare** sürüyordu. İki şey yaptım. Birincisi: yerçekimi kaymasını pikselden bir kez çıkardım. Pikselin kendi açı dilimi ve komşu dilim dışındaki kıvılcımlar o pikseli aydınlatamıyor; bu yüzden 48 yerine 2 kıvılcım hesaplanıyor (kosinüs teoremiyle, trig yok). İkincisi: zarı hash12 yerine altın oran dizisi `fract(i·0.618034 + tohum)` yaptım. Sonuç 89 ms. 48 kıvılcım, i'ye ve uSeed'e bağlı zar mantığı ve konum formülü aynı. Fark şu: "sabit sınırlı for i = 0..47" yerine 2 kez çağrılan bir yardımcı fonksiyon var; dizi EFEKT_YAZMA §7-2'de belgelendi.
- lightleak: 3 noise2 lekeli sürüm **~260 ms** sürüyordu. Şimdi 2 gauss lekesi var (kenar boyunca üçgen dalgayla gidip geliyor), kenar kıvrımı için 2 sinüs kullanılıyor; süre 60 ms. **Promptta istenen "noise2 lekesi" artık yok**, çünkü 2–3 noise2 en az 130–190 ms tutuyor. Görüntü benzer (light_effects.png'ye bakılabilir). Kenar maskesi, renkler, zarf ve hız parametresi istendiği gibi.
- shockring: formül birebir (pow + exp). pow'u yaklaşık bir ifadeyle değiştirmek ~4 ms kazandırıyordu; formülden sapmamak için yapmadım.
- speedlines: tek hash12 kullanılıyor, ikinci sayı ondan türetiliyor; smoothstep yerine doğrusal kenar. Süre 72'den 67 ms'ye indi.

### Tahminler
- Hız ölçümleri makine yüküne göre ±%10 oynuyor. vfxcli check-effect tahmini Step14'ten düşük çıkıyor (sparks: tahmin 52, Step14 89). Muhtemel sebep: tahmin overlay'in ek kopya geçişini saymıyor.

### BM'den istekler
1. 25 ms hedefi CPU Skia'da bu tür ışık efektleri için gerçekçi değil. Hedefin (ör. strict ≤ 100, "hafif" ≤ 60) ya da lightleak'teki noise2 şartının yeniden karara bağlanması gerekiyor.
2. Şablonun arayüze bağlanması: `EffectTemplates.NewLightEffectText` hazır, ama "Yeni efekt → Işık (add)" seçeneği G33/G26'nın dosyalarında (ShaderEditorForm / EffectManagerForm / EditorForm). Ben dokunmadım.
3. Kontak sayfası: altın görüntünün ortasındaki beyaz daire `add` efektlerini gizliyor. İleride overlay altın kareleri için koyu bir test görüntüsü düşünülebilir.
4. EffectTrial/vfxcli ağırlık tahminine overlay'in ek kopya geçişi eklenebilir (Engine/G32 alanı).

### `git status --short` (yalnız G28 dosyaları)
```
 M MyProject.Effects/EffectChain.cs
 M MyProject.Effects/EffectDescriptor.cs
 M MyProject.UI/Effects/EffectTemplates.cs
 M docs/EFEKT_YAZMA.md
 M tools/EffectsSandbox/Program.cs        (ortak; G29/G30 satırları da burada)
?? MyProject.Effects/BuiltIn/lightleak.sksl
?? MyProject.Effects/BuiltIn/shockring.sksl
?? MyProject.Effects/BuiltIn/sparks.sksl
?? MyProject.Effects/BuiltIn/speedlines.sksl
?? tools/EffectsSandbox/golden/lightleak.png
?? tools/EffectsSandbox/golden/shockring.png
?? tools/EffectsSandbox/golden/sparks.png
?? tools/EffectsSandbox/golden/speedlines.png
```
Sorunlar: tur, kullanım sınırı yüzünden bir gün durdu; kaldığım yerden devam ettim, iş kaybı olmadı. Paralel koşudan kaynaklanan sahte KALDI görmedim.

### Ne öğrendik? (öğrenciye)
`add` ışığı kareye düpedüz ekler: sonuç = kare + ışık. 0.25 gri üstüne 0.5 ışık 0.75 olur. Parlak yerde toplam 1'i geçer ve beyaza doyar; şok halkası ve kıvılcımlardaki "patlama" hissi buradan gelir. `screen` ise sonuç = 1 − (1−kare)(1−ışık) hesaplar. Aynı örnekte 0.625 çıkar; sonuç hiçbir zaman 1'i aşmaz ve zaten parlak olan yeri çok az değiştirir. Bu yüzden ışık sızıntısı gibi yumuşak, "film" görünümlü ışıklara uyar. Siyah zemin yöntemi alfadan daha sağlamdır, çünkü siyah hem `add`'de hem `screen`'de matematiksel olarak etkisizdir (k + 0 = k). Efektin "ne kadar görüneceği" ayrı bir saydamlık kanalında değil, ışığın kendi parlaklığında durur. Kareler opak olduğu için premultiply/düz alfa karışıklığı, kenar halesi ya da sıkıştırmada kaybolan alfa kanalı gibi dertler de çıkmaz. Ek ders: piksel başına çalışan kodda "her pikselde 48 kıvılcımı topla" yerine "bu pikseli hangi kıvılcım aydınlatabilir?" diye sormak işi 30 kattan fazla hızlandırdı.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay (hız hedefi düzeltildi). BM strict check.ps1 (tek başına, 2026-10-24): çıkış 0, 13 sandbox, ~5,5 dk. 25 ms hedefi BM'nin hatası (CPU Skia'da M1 efektleri de 13–48 ms); ölçülen 37–89 ms, kapı 100 ms. lightleak noise2 yerine gauss lekesi: kabul. light_effects.png'ye bakıldı: blend doğru. Küçük: sparks tepe anında tek nokta, %35'te çok soluk; shockring tepe anında küçük → sağlamlaştırmada gerçek klipte bak, gerekirse varsayılanları büyüt.
