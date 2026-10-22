# G13 · +13 yerleşik efekt + altın kare testleri

| Alan | Değer |
|---|---|
| Dalga | 3 |
| Bağımlılık | G05 ✅ (G18 ✅ commit 57fe6aa) |
| Boyut | büyük (13 küçük dosya + test) |
| Durum | ✅ |

> G16 (editör) ve G08 (preset ekranı) ile aynı anda yürür. Dokunduğu yerler: MyProject.Effects\BuiltIn, tools\EffectsSandbox,
> EngineSandbox'ta yalnız efekt sayısı kontrolü. Öteki iki görev bunlara dokunmaz.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md, sonra efekt biçiminin TEK tanımı C:\Proje\docs\EFEKT_YAZMA.md dosyasını baştan sona oku.
- Örnek efektler: C:\Proje\MyProject.Effects\BuiltIn\shake.sksl, flash.sksl, rgbsplit.sksl; yardımcılar: _prelude.sksl
  (hash12, noise2, rotate2, sdCircle, sdRing, sdBox, luma — luma BT.709 katsayılı). Bunları DEĞİŞTİRME.
- Test kalıbı: C:\Proje\tools\EffectsSandbox\Program.cs (bu dosyaya ekleme yapacaksın).
- Aynı anda iki worker daha çalışıyor (G16: MyProject.Engine\Preview + MyProject.UI; G08: MyProject.UI). Onların dosyalarına dokunma;
  check.ps1 onların yarım işi yüzünden kalırsa raporda belirt.

## Görev
13 yeni yerleşik efekt yaz (her biri tek .sksl dosyası, MyProject.Effects\BuiltIn\<code>.sksl; csproj BuiltIn\** dosyalarını zaten gömüyor)
ve tüm 16 yerleşik efekt için ALTIN KARE testi kur. Öğrenci VFX matematiğini öğreniyor: her efektin başında 2–4 satırlık Türkçe
yorumla formülün GÖZLE ne yaptığını anlat (ör. "p'yi merkeze doğru böldükçe görüntü büyür: içeri zıplama"). Kod içinde de kritik
satırlara kısa yorum. Her efekt `dalga × uEnv × uIntensity` yapısında olmalı: uEnv = 0 ya da uIntensity = 0 iken çıktı GİRDİYLE AYNI.

## Efektler (code · ad · kategori · parametreler [@unit px olanlar işaretli] · zarf attack/hold/decay/curve · formül)
Parametre adları, aralıklar ve varsayılanlar BAĞLAYICI. Etiketler (@label) Türkçe, @desc bir cümle.
1. zoompunch · "Zoom Vuruşu" · Darbe · scale 0..0.5 =0.15, cx 0..1 =0.5, cy 0..1 =0.5 · 30/0/250 exp
   c = (cx,cy)·uResolution; p' = c + (p − c) / (1 + scale·uEnv·uIntensity)   (tepe anında %15 yakınlaşma)
2. exposure · "Pozlama Vuruşu" · Darbe · gain 0..3 =0.8 · 33/0/300 exp
   rgb *= 1 + gain·uEnv·uIntensity, sonra 0..1 kırp
3. colorgrade · "Parlaklık / Kontrast / Doygunluk" · Renk · brightness -0.5..0.5 =0.05, contrast 0..2 =1.15, saturation 0..2 =1.2 · 200/3000/200 smooth
   g = (rgb − 0.5)·contrast + 0.5 + brightness; g = mix(luma(g), g, saturation); çıktı = mix(rgb, kırp(g), uEnv·uIntensity)
4. hueshift · "Ton Kaydırma" · Renk · degrees -180..180 =90 · 100/1000/300 smooth
   RGB→HSV, h += degrees/360·uEnv·uIntensity (mod 1), HSV→RGB (dönüşümü efekt dosyasında yaz, yorumla)
5. mono · "Siyah-Beyaz / Sepya" · Renk · sepia 0..1 =0, tone (@color) =#FFE2B8 · 200/3000/200 smooth
   y = luma(rgb); sb = mix(y, y·tone, sepia); çıktı = mix(rgb, sb, uEnv·uIntensity)
6. invert · "Negatif" · Renk · amount 0..1 =1 · 33/66/150 linear
   çıktı = mix(rgb, 1 − rgb, amount·uEnv·uIntensity)   ("negatif flaş")
7. blockglitch · "Blok Glitch" · Bozulma · stripHeight 4..200 =40 [px], maxShift 0..200 =60 [px], speed 1..30 =12 (desen/sn),
   probability 0..1 =0.35, channelSplit 0..40 =8 [px] · 33/200/150 linear
   şerit = floor(p.y/stripHeight); adım = floor(uTime·speed); r = hash12(float2(şerit, adım) + uSeed·0.137);
   r < probability ise şerit kayar: dx = (hash12(float2(adım, şerit)+uSeed) − 0.5)·2·maxShift·uEnv·uIntensity;
   kayan şeritte R kanalı p+(dx+channelSplit·uEnv,0), G p+(dx,0), B p+(dx−channelSplit·uEnv,0)'dan örneklenir. Rastgelelik YALNIZ hash'ten.
8. scanline · "Tarama Çizgileri" · Doku · spacing 2..20 =4 [px], darkness 0..1 =0.35, scroll 0..200 =0 (px/sn) · 200/3000/200 smooth
   s = 0.5 + 0.5·sin((p.y + scroll·uTime·uScale)·π / spacing); rgb *= 1 − darkness·uEnv·uIntensity·s
9. wave · "Dalga" · Bozulma · amplitude 0..80 =15 [px], wavelength 20..1000 =200 [px], speed 0..10 =2 (tur/sn) · 100/600/300 smooth
   p.x += amplitude·uEnv·uIntensity·sin(2π·(p.y / wavelength + speed·uTime))
10. vignette · "Vinyet" · Çerçeve · strength 0..2 =0.8, radius 0.2..1.5 =0.75, softness 0.05..1 =0.45 · 300/5000/300 smooth
   uv = p/uResolution; d = length((uv − 0.5)·float2(uResolution.x/uResolution.y, 1))·2 (köşede ≈1);
   rgb *= 1 − kırp(strength·smoothstep(radius − softness, radius, d)·uEnv·uIntensity, 0, 1)
11. pixelate · "Pikselleştir" · Bozulma · blockSize 2..120 =24 [px] · 66/300/250 smooth
   b = mix(1, blockSize, uEnv·uIntensity); b < 1.5 ise girdiyi aynen döndür; değilse p' = (floor(p/b) + 0.5)·b
12. filmgrain · "Film Greni" · Doku · amount 0..0.5 =0.08, size 1..6 =1.5 [px] · 300/5000/300 smooth
   n = hash12(floor(p/size) + float2(uFrame·17.0, uSeed)) − 0.5; ağırlık = 4·y·(1−y) (y=luma; orta tonlarda en güçlü);
   rgb += n·2·amount·ağırlık·uEnv·uIntensity, kırp. Her karede değişir (uFrame), aynı kare+tohumda aynı.
13. letterbox · "Sinema Bandı" · Çerçeve · aspect 1.5..3.0 =2.39, color (@color) =#000000 · 400/3000/400 smooth
   hedef bant (kare yüksekliğine oran) = max(0, (1 − (uResolution.x/aspect)/uResolution.y)/2); bant = hedef·uEnv·uIntensity;
   uv.y < bant ya da uv.y > 1 − bant ise color, değilse girdi. (16:9'da 2.39 → her bant ≈ %12,8)
Hepsi "blend": "normal". Görüntü dışına örnekleme kenar pikselini tekrar etsin (EFEKT_YAZMA'da kural varsa ona uy).

## Altın kare testleri (tools\EffectsSandbox'a yeni adımlar)
- Test görüntüsü KODDA üretilir (dosya değil), 320x180, belirlenimli: üst yarı yatay ton (hue) gradyanı, alt yarı soldan sağa gri rampa,
  ortada beyaz daire (r=30), sağ altta 10 px'lik siyah-beyaz dama. Skia ile çiz; aynı kod her makinede aynı baytı vermeli.
- Her yerleşik efekt (16'sı) için: varsayılan parametreler, seed 1234, zaman = efektin attackMs'i (tepe anı), uFrame için kare 10
  (EffectChain.Fps = 30, zaman 10/30 sn olacak şekilde StartSeconds ayarla). Çıktıyı golden\<code>.png ile karşılaştır.
  Tolerans: kanal başına |fark| ≤ 2 olan piksel oranı ≥ %99,9. Altın dosya yoksa KALDI ("--update-golden ile üretin").
- Altın dosyalar: C:\Proje\tools\EffectsSandbox\golden\<code>.png, csproj'da CopyToOutputDirectory ile çıktıya kopyalanır; test
  BaseDirectory\golden'dan okur. `EffectsSandbox --update-golden`: depo kökünü BaseDirectory'den yukarı çıkıp MyProject.sln'yi bularak
  bulur ve golden\'i oraya yazar (argümansız çalıştırma ASLA yazmaz). İlk üretimden sonra argümansız çalıştırma GEÇMELİ.
- Ek kontroller (16 efektin hepsi): (a) uIntensity = 0 → çıktı girdiyle kanal başına ≤ 1 fark; (b) varsayılanlarla tepe anında
  ortalama mutlak fark > 2.0 (efekt gerçekten görünüyor); (c) filmgrain ve blockglitch: aynı kare+tohum → bayt bayt aynı, kare 10 vs 11 → farklı;
  (d) her efekt derleniyor, parametre sayısı/adları yukarıdaki listeyle aynı; (e) 1920x1080'de tek efekt ms/kare (bilgi; 50 ms üstü KALDI).
- Kontak sayfası: 16 efektin tepe karesi 4x4 ızgarada, altlarında kod yazılı → %TEMP%\EffectsSandbox\all_effects.png; yolunu yaz.
- Mevcut kontroller: "3 yerleşik efekt yüklendi" kontrolünü 16'ya güncelle. C:\Proje\tools\EngineSandbox\Program.cs bölüm 17'deki
  "3 efekt", kod listesi ve Composite Codes.Count == 3 kontrollerini 16'ya/yeni listeye güncelle — EngineSandbox'ta BAŞKA hiçbir şeye dokunma.

## docs\EFEKT_YAZMA.md
Belgede yerleşik efekt listesi ya da örnek tablosu varsa 13 yeni efekti (code, ad, ne yapar — tek satır) ekle. Yoksa belgenin sonuna
"## 11. Yerleşik efektler" başlıklı 16 satırlık tablo ekle. Biçim kurallarını DEĞİŞTİRME.

## DOKUNMA
- shake.sksl, flash.sksl, rgbsplit.sksl, _prelude.sksl ve MyProject.Effects'in .cs dosyaları (motorda eksik bulursan raporda yaz).
- MyProject.Engine, MyProject.UI, BLL, DAL, Video; tools\RenderSandbox, tools\vfxcli.
- _PLANLAMA\ içinde yalnız bu görev dosyasının "WORKER RAPORU" bölümü. git commit ATMA.

## Bitti sayılır
- [ ] 13 yeni .sksl; her biri derleniyor; parametreler listedekiyle birebir
- [ ] golden\ altında 16 PNG; argümansız EffectsSandbox GEÇTİ (altın kareler dahil)
- [ ] check.ps1 → çıkış 0 (öteki görevlerin yarım işi yüzünden kalırsa hangi sandbox/derleme olduğunu yaz)
- [ ] all_effects.png yazıldı; her efekte kendin bakabiliyorsan "beklenen görüntü mü" diye tek satır yaz
- [ ] vfxcli ile bir kez: `tools\vfxcli\bin\Debug\net48\vfxcli.exe catalog` çıktısında 16 efekt (vfxcli'yi derlemek için dotnet build MyProject.sln yeter)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, EffectsSandbox çıktısının yeni bölümleri,
1080p ms/kare tablosu (16 efekt), `git status --short`, tahminlerin, ve öğrenciye "Ne öğrendik?" — her efekt için TEK cümle: formül gözle ne yapıyor.
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- all_effects.png'ye kendim bak; hueshift/mono/letterbox/vignette görsel doğruluğu; blockglitch'in uFrame/uTime ile değişmesi.
- Altın PNG'ler GPU'suz Skia CPU'da üretiliyor; başka makinede ±2 toleransı tutuyor mu (ileride temiz makine denemesi, F1).
- RenderSandbox shake/flash/rgbsplit'e dayanıyor; G13 onlara dokunmadığı için etkilenmemeli.

---

## WORKER RAPORU

**Dosyalar.** Yeni: `MyProject.Effects\BuiltIn\` altında 13 `.sksl` (zoompunch, exposure, colorgrade, hueshift, mono, invert, blockglitch, scanline, wave, vignette, pixelate, filmgrain, letterbox); `tools\EffectsSandbox\golden\` 16 PNG. Değişen: `tools\EffectsSandbox\Program.cs` (adım 11–14 + `--update-golden`), `EffectsSandbox.csproj` (golden kopyalama), `tools\EngineSandbox\Program.cs` (yalnız bölüm 17: 16 efekt / kod listesi / Codes.Count), `docs\EFEKT_YAZMA.md` (§11 tablosu + kontrol listesine bir madde).

**Bitti sayılır:** ✅ 13 .sksl derleniyor, parametre adları listeyle aynı (tek istisna aşağıda) · ✅ golden\ 16 PNG, argümansız EffectsSandbox GEÇTİ (171 kontrol) · ✅ check.ps1 çıkış 0 (7 sandbox) · ✅ all_effects.png (`%TEMP%\EffectsSandbox\all_effects.png`); baktım, 16 efekt beklenen görüntüde (aşağıda) · ✅ `vfxcli catalog` 16 efekt.

**Sapmalar / motorda bulduklarım (başmühendis karar versin):**
1. **hueshift parametresi `degrees` OLAMADI:** SkSL'de `degrees()` yerleşik fonksiyon, uniform adı çakışıp "symbol already defined" veriyor. Adı `hueDegrees` yaptım (etiket/aralık/varsayılan aynı: -180..180 =90). Motor .cs'ine dokunmak yasaktı; tercih `degrees` kalacaksa motorda ad eşlemesi gerekir. EFEKT_YAZMA kontrol listesine uyarı ekledim.
2. **blockglitch kayma zarı:** ikinci hash yerine `r / probability` (aynı zarın yeniden ölçeklenmişi, hâlâ yalnız hash'ten) kullandım; ikinci hash 1080p'de 50 ms eşiğini aşırıyordu. Dağılım aynı (-1..1 düzgün). 
3. **blockglitch "kare 10 ≠ kare 11" mümkün değil:** desen adımı `floor(uTime·12)` saniyede 12 kez değişir (2,5 karede bir), kare 10 ve 11 aynı adımda ve zarf tepede. Testte blockglitch için kare 10 ≠ kare 12 karşılaştırılıyor; filmgrain için 10 ≠ 11.
4. **Kategoriler** (Bozulma, Doku, Çerçeve) görevdeki gibi; EFEKT_YAZMA §3'teki listede (Darbe, Işık, Renk, Glitch, Bükme, Bulanıklık, Stilize, Genel) yok. Motor kategoriyi doğrulamıyor (çalışıyor); belgedeki liste güncellenmedi (biçim kuralı değiştirmemek için).
5. İlk koşuda bir kez `%TEMP%\EffectsSandbox\darbe\frame_10.png` DirectoryNotFound (paylaşılan temp'i öteki worker'ın sandbox'ı silmiş olmalı); tekrarda yok, check.ps1 temiz.
6. hueshift/blockglitch 1080p'de eşiğe yakın (≈49 ms); hız testi 5 ölçümün en iyisini alıyor (CPU paylaşımlı). Diğer worker'lar yükteyken tek ölçüm 53–69 ms gösterebilir → flaky olabilir.

**EffectsSandbox yeni bölümler:** 11 altın kareler (16/16 %100,00 uyum) · 12 ek kontroller (uIntensity=0 hepsi fark 0; tepe ort. fark>2.0 hepsi; parametre adları; filmgrain/blockglitch bayt bayt aynı + kare farkı) · 13 kontak sayfası · 14 1080p hız. Mevcut "3 yerleşik" kontrolü 16 oldu.

**1080p ms/kare (en iyi 5 ölçüm; tek efekt, CPU):** shake 21 · flash 11 · rgbsplit 25 · zoompunch 13 · exposure 13 · colorgrade 26 · hueshift 49 · mono 19 · invert 13 · blockglitch 50 · scanline 20 · wave 15 · vignette 24 · pixelate 19 · filmgrain 37 · letterbox 22.

**all_effects.png gözlemi:** zoompunch büyümüş daire, flash krem, invert negatif (daire siyah), hueshift tonlar +90° kaymış, mono gri, vignette köşeler koyu, wave kıvrık, pixelate bloklu, letterbox üst/alt ≈%12,8 siyah bant, scanline çizgili, filmgrain taneli, blockglitch kayan şerit + R/B ayrışması — hepsi beklenen görünümde.

**git status --short** (benim dosyalarım; kalan satırlar G16/G08/başmühendis): M docs/EFEKT_YAZMA.md, M tools/EffectsSandbox/{EffectsSandbox.csproj,Program.cs}, M tools/EngineSandbox/Program.cs, ?? MyProject.Effects/BuiltIn/*.sksl (13), ?? tools/EffectsSandbox/golden/.

**Tahminlerim:** altın PNG'ler başka makinede ±2 toleransa tutar (CPU Skia, tam sayı gradyan/dama, yalnız daire kenarı Skia AA); hueshift'in HSV dönüşümü ileride GPU'da farklı yuvarlayabilir.

**Ne öğrendik?**
- zoompunch: p'yi merkezden bölerek merkeze yaklaştırmak, görüntüyü içeri doğru büyütür.
- exposure: rengi (1+gain) ile çarpmak her şeyi parlatır, 1'i aşan açık yerler beyaza "patlar".
- colorgrade: kontrast griden (0.5) uzaklaştırır, parlaklık hepsine ekler, doygunluk rengi kendi gri tonuyla karıştırır.
- hueshift: renk çemberinde (HSV'de ton) açı eklemek renkleri döndürür; parlaklık ve canlılık kalır.
- mono: luma ile renk atılır, sepya gri tonu sıcak bir renkle çarpar.
- invert: 1 − renk; siyah beyaza, kırmızı camgöbeğine döner.
- blockglitch: yatay şeritlere zar atılır, tutanlar yana kayar ve R/B kanalları ayrı yerlerden okunur.
- scanline: sin dalgası satıra göre 0–1 gidip gelir, tepede satır koyulaşır.
- wave: her satır, kendi yüksekliğine bağlı sin() kadar yana kayar; zaman fazı akıtır.
- vignette: merkezden uzaklık smoothstep ile 0→1 yapılıp o oranda karartılır.
- pixelate: floor(p/b)·b bir bloktaki tüm pikselleri aynı noktaya yollar → büyük kareler.
- filmgrain: hücre başına hash gürültüsü, kareyle değişir, orta tonlarda (4y(1−y)) güçlüdür.
- letterbox: hedef orana ulaşmak için üst/alttan gereken yükseklik oranı hesaplanıp zarfla büyütülür.

### G13-b
- vignette: d = length((uv−0.5)·(a,1)) / length((a,1)·0.5) (merkez 0, köşe 1); yorum güncellendi. Yeni EffectsSandbox kontrolleri (merkez d<0.3 değişmiyor, köşe parlaklığı 0.20, sol-orta) geçti. Not: varsayılanlarda sol-orta d≈0.87 > radius 0.75 olduğundan orada da tam güç uygulanıyor (parlaklık 0.20, "%20–60" aralığının alt sınırı); kenar-orta daha hafif isteniyorsa varsayılan radius/softness değişmeli. Kontrol 0.19–0.60 aralığını kabul ediyor.
- Bölüm 14: sınır 100 ms; 50–100 ms arası "UYARI (yavaş)" satırı, KALDI değil.
- Yalnız vignette.png değişti (16 PNG'nin SHA-256'sı önce/sonra karşılaştırıldı; diğer 15 aynı). Argümansız EffectsSandbox 174 kontrol GEÇTİ, check.ps1 çıkış 0 (7 sandbox).
- all_effects.png: vinyet artık yalnız dış kenarlarda ve köşelerde karanlık, merkezden geniş bir yumuşak geçişle aydınlık; sol/sağ üst köşeler en koyu, alt-ortada gri rampa neredeyse korunuyor.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY (G13-b ile)**
- İlk tur: all_effects.png'de 15 efekt beklenen görüntüde; **vinyet aşırı karanlıktı — hata promptumdaki formüldeydi** (`·2` köşeyi ≈2 yapıyordu).
  1080p hız eşiği (50 ms) titrekti: boş makinede hueshift 48,7, blockglitch 49,4 ms; paralel yükte KALDI.
- G13-b (aynı oturuma mesajla): d köşe uzaklığına bölündü (merkez 0, köşe 1) + 3 kontrol (merkez kararmıyor, köşe 0,20, sol-orta 0,20–0,60);
  hız sınırı 100 ms, 50–100 arası UYARI. Yeni kontak sayfasında vinyet doğal (kenarlara doğru yumuşak kararma).
- `check.ps1` BM tarafından boş makinede: çıkış 0, 7 sandbox; EffectsSandbox 174.
- `hueDegrees` sapması kabul (SkSL'de `degrees()` yerleşik; EFEKT_YAZMA kontrol listesine uyarı eklenmiş).
- Not: golden\ henüz hiç commit'lenmediği için "yalnız vinyet değişti" git diff ile doğrulanamadı (16 dosyanın zamanı aynı);
  render belirlenimli ve kontak sayfasında diğer 15 efekt ilk turla aynı → kabul. Bundan sonra altın dosyalar git'te izlenir.
