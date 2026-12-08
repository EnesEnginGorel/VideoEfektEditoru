# F — Edit kitlesinin çekirdek efektleri: "iyi sürüm" tanımı ve bizim eksiklerimiz

Tarih: 2026-12-08. Yöntem: yerel ölçümler (`C:\Herself\_PLANLAMA\OGRENME_TIKTOK_EDIT.md`, `EDITOR_GERIBILDIRIM.md`, `tiktok_analiz\sonuc\*.json`),
bizim SkSL kodu (`C:\Proje\MyProject.Effects\BuiltIn\`) ve web araması.

**Dürüstlük notu (önce oku):** Web araması bu konuda zayıf çıktı. Reddit r/AfterEffects, AMV forum içerikleri ve YouTube eğitimleri
araçla okunamadı. Aşağıda **[K]** = kaynaklı (bağlantı var), **[Ö]** = yerel ölçüm, **[T]** = benim tahminim / sektör genel bilgisi;
doğrulanmadı, A/B ile sınanmalı. Efekt "kullanım sıklığı" için sayısal kanıt YOK: 17 videonun ölçümü kesme, flaş ve hareket miktarını
veriyor, hangi efekt kullanıldığını vermiyor. Niş sıralamaları [T]'dir (Fang Yuan edit'leri ile iki CapCut/Hollyland rehberinden destekli).

---

## 1. Kullanım sıralaması

Yerel ölçümden çıkan somut kanıtlar [Ö]: kesmelerin %75–95'i vuruşa ≤80 ms oturuyor; beyaz flaş en sık efekt (v09: 61 sn'de 85 flaş);
plan içi hareket 5–23 (kare farkı), bizim edit2 ~1; geçişlerin çoğu sert kesme + beyaz flaş + hareket bulanıklığı savrulması;
yumuşak çapraz geçiş (fade) neredeyse yok; v13'te 3B kart geçişi, v05'te halftone/ızgara bozulma, v14'te ışık süpürmesi + bokeh + anamorfik çizgi.

Hollyland sporcu-edit rehberi [K]: hız rampası (CapCut "Hero", "Montage" önayarları) sporun tanımlayıcı tekniği; sarsıntı çarpışma/iniş anlarında,
**tüm edit'te yalnız 2–3 kez**; renk düzeni tek filtre + "hepsine uygula". CapCut rehberi [K]: aynı karede sarsıntı+bulanıklık+strobe+zoom+ağır çekimi üst üste bindirme.
CapCut mobil otomatik velocity önayarları [K]: *Flash, Retro Zoom, Fade Blur, Blur Shake, Rainbow*; hız eğrisi 0.1x–10x.

Sıralama (1 = en çok kullanılan). Bizde karşılığı sağ sütunda.

| # | Anime / AMV | Futbol | Oyun (montaj/klip) | Velocity | Bizde |
|---|---|---|---|---|---|
| 1 | Vuruşa kesme + flaş | Hız rampası (yavaş-hızlı) | Zoom vuruşu + sarsıntı (kill/hit) | Hız rampası (eğri) | flash, applySpeedRamp |
| 2 | Sarsıntı (pozisyon+dönme) | Zoom vuruşu (gol/dribling) | Sarsıntı | Yön bulanıklığı | shake, rotshake |
| 3 | Zoom vuruşu / pulse | Renk düzeni (kontrast, teal-orange) | RGB split / kromatik | Zoom/pulse | zoompunch |
| 4 | RGB split | Parıltı (glow/bloom) | Flaş | Sarsıntı | rgbsplit, glow |
| 5 | Yön / zoom bulanıklığı geçişi (whip, zoom) | Sarsıntı (vuruş/şut anı) | Glitch / blok glitch | Flaş | whip, zoomin, motionblur |
| 6 | Parıltı / bloom + ışık sızıntısı | Flaş | Vinyet + renk düzeni | Zoom bulanıklığı | glow, lightleak |
| 7 | Hız rampası (kare kare, ağır çekim) | Yön bulanıklığı geçişi | Hız rampası | RGB split | SpeedRamps.cs |
| 8 | Hız çizgileri, darbe çerçevesi (impact frame) | Vinyet, letterbox | Kromatik + CRT/scanline | Glitch | speedlines (impact frame yok) |
| 9 | Glitch (blok, dilim) | Slow-mo + optik akış | Strobe | Parıltı | glitchslice, blockglitch |
| 10 | Renk: siyah-beyaz, yüksek kontrast, teal-turuncu | Zoom bulanıklığı | Posterize/halftone | Renk düzeni | colorgrade, duotone, posterize |
| 11 | Film greni | Hız çizgileri (nadir) | Zoom bulanıklığı | Ayna/tekrar (motion tile) | filmgrain, mirror(farklı) |
| 12 | Halftone / manga paneli | Ağır çekimde kare dondurma | Hız çizgileri | Vinyet | halftone |
| 13 | Ters renk (invert) flaşı | Işık sızıntısı | Sparks/parçacık | Film greni | invert |
| 14 | VHS / scanline | VHS/film greni | Lensflare | Strobe | vhs |
| 15 | Işık sızıntısı | Slide/push geçişi | Wiggle | Kamera sekmesi | lightleak, bounce |
| 16 | Anamorfik çizgi / lens flare | Letterbox | Ayna | Posterize | lensflare (streak yok) |
| 17 | Kamera sekmesi, squash | Strobe | Shockring | Halftone | bounce, squash |
| 18 | Dalga/ripple bozulması | Sparks | Tunnel | Bulge | wave, ripple |
| 19 | Strobe | — | — | — | strobe |

Not: bu tablo [T]. Niş ayrımı (özellikle futbol ve oyun) için ölçüm yok; Fang Yuan edit'leri anime niş sayılır.

Boşluk: **hiçbir niş için ölçülmüş bir "efekt sayımı" yok.** Öneri: 30–50 videoyu ffmpeg sahne tespiti + kare farkı (§4) ile
sınıflayıp flaş, sarsıntı, zoom darbesi, bulanıklık geçişi olaylarını saymak.

---

## 2. "İyi sürüm" tanımı (sayılarla)

Kaynaklı sayılar:
- **Sapphire S_Shake** [K: [Boris FX belgesi](https://borisfx.com/documentation/sapphire/ae/shake/)]: Amplitude 1, Frequency 8 (varsayılan);
  X, Y ve **Tilt (dönme)** ve **Z (yakınlaşma)** ayrı ayrı rastgele (Rand Amp/Freq) ve dalga (Wave) bileşenli; Style: Normal / Twitchy (durgun+hızlı karışık) / Jumpy (ani sarsıntı + yavaş sürüklenme);
  **Motion Blur** ve **Mo Blur Length** var; kenar için **Wrap: No / Tile / Reflect** (varsayılan Reflect); tohum ile tekrarlanabilir.
- **Boris FX AE eğitimi** [K: [shake-effect-after-effects-tutorial](https://borisfx.com/blog/shake-effect-after-effects-tutorial/)]:
  Amplitude 6 → ~20 kare sonra 0 (Easy Ease), **Frequency 15**, X Rand Amp 100, Y Rand Amp 150, **Tilt Rand Amp 5**, Motion Blur açık;
  ifade yolunda "rotation ~3, position ~550" ve ardışık anahtarlar arası 2–3 kare = sert sarsıntı.
- **School of Motion** [K: [camera shake](https://www.schoolofmotion.com/blog/how-to-simulate-camera-shake-adobe-after-effects)]:
  wiggle frekans 1, genlik 25 = hafif (belgesel) sarsıntı; kenarlar için katmanı büyütmek gerekir (değer verilmemiş).
- **Zoom bulanıklığı geçişi** [K: [AEJuice](https://aejuice.com/blog/how-to-create-a-smooth-zoom-blur-transition-in-after-effects/)]:
  ~20 kare (≈0.67 s @30 fps), ölçek %100 → **~%250** → %100, bulanıklık 0 → ~60 → 0, Easy Ease. (Bizim zoomin: ölçek 1→1.5, bkz. §3.)
- **Hız rampası** [K: [CapCut](https://www.capcut.com/resource/how-to-do-velocity-on-capcut)]: eğri 0.1x–10x; "smooth slow-mo" (kare ara değerleme) seçeneği.
  Ara değerleme: kare kopyalama yerine optik akış gerekir [K: [Adobe](https://www.adobe.com/learn/premiere-pro/web/slow-motion)];
  Twixtor genelde en temiz, ama render süresi çok uzun [K: [Digital Production](https://digitalproduction.com/2024/04/12/the-discovery-of-slowness/), tek test].

Aşağıdakiler yerel ölçümden [Ö] veya benim sentezim [T]. Kabul ölçütleri A/B ile kesinleştirilecek.

### 2.1 Shake (sarsıntı)
| Özellik | İyi sürüm |
|---|---|
| Eksenler | **Konum (x,y) + dönme + ölçek (z) birlikte**; dönme 1–5° tepe, ölçek ±%1–3 [K+T] |
| Rastgelelik | Gürültü/wiggle (sinüs değil); karışık frekans: ~12–20 Hz hızlı bileşen + 2–4 Hz sürüklenme (Jumpy/Twitchy mantığı) [K+T] |
| Genlik | 1080p'de vuruşta 20–80 px, hafif 3–10 px (hepsi [T]); hızlı edit'te 0.1–0.3 s |
| Zarf | **Tepe 0–1 kare (≤33 ms)**, sönüm 150–400 ms, üstel/ease-out; Boris örneği ~20 kare (0.67 s) sert; hafif için kısa [K+T] |
| Hareket bulanıklığı | Açık; bulanıklık yönü anlık hız yönünde, uzunluk ∝ hız; 16+ örnek (adım ≤4–6 px) [T] |
| Kenar | Siyah kenar YOK: Reflect/ayna ya da ölçek-büyütme; ayna daha iyi çünkü çerçeve büyümez [K] |
| Vuruş eşzamanı | Tepe, vuruş anına ≤1 kare (≤33 ms); kesmenin ilk karesinde başlar (kesme kuralı ölçümü: ≤80 ms [Ö]) |
| Kullanım sıklığı | Edit'te 2–3 vurgu anı [K: Hollyland]; her vuruşta değil |

### 2.2 Zoom punch / bounce
- Ölçek 1.0 → 1.08–1.25 (≈ 2–6 kare), sonra ease-out ile 1'e **veya** aşırı atış (overshoot) yapıp yay gibi oturma (sönümlü yay) [T].
- Merkez: konu (yüz/top); isteğe bağlı çok hafif dönme (±1°).
- Yanında zoom bulanıklığı (en az tepe karelerinde) ve kısa flaş; vuruşla ≤1 kare.
- Hareket bulanıklığı olmadan zoom, "dijital" görünür.

### 2.3 Flaş
- Beyaz kare, **tepe tam 1 kare** (33 ms), sönüm 3–8 kare (100–250 ms); "ışık" gibi (lineer toplama) [Ö: v09 85 flaş; T].
- Kırmızı/renkli tam kare flaş vurgu anında [Ö: v05]; yönlü ışık süpürmesi [Ö: v14].
- Sık kullanımda tavan yumuşak olmalı (beyaz patlama değil); epilepsi uyarısı (WCAG: saniyede 3'ten fazla parlama yok) [K: CapCut rehberleri].

### 2.4 RGB split / kromatik
- Kayma 0.3–1.5% genişlik (1080p'de ~6–30 px) vuruşta, 3–6 karede toparlanma [T].
- İki biçim: **yönlü** (hareket yönünde) ve **radyal** (köşelerde güçlü); iyisi kayma yönünü hareketle birleştirir.
- Yalnız R ve B değil: yeşil kanal ters yönde küçük pay; kanallar toplama karışımı (screen) ile birleştirilirse "parlak" görünür [T].

### 2.5 Yön / zoom bulanıklığı geçişleri, whip
- Süre 8–15 kare (250–500 ms); kesme **tepe bulanıklıkta**; ease: üstel ivmelenme + hızlı durma [K+T].
- Bulanıklık uzunluğu tepede kare boyunun %15–40'ı; **örnek sayısı ≥16–32 ya da rastgele sapma (jitter)**, aksi halde "hayalet" görüntüler [T].
- Zoom geçişi: ölçek ~%250'ye kadar [K: AEJuice]; giren klip ters yönden gelir (aynı yön kuralı: bizde var).
- Kenar: ayna/yansıma (AE Motion Tile + Mirror Edges mantığı) ya da kenar sabitleme; siyah kenar yok. [T: Reddit/AE forumundan doğrulanmadı]
- RGB kayması + hafif ölçek aynı karede; ses: whoosh (EDITOR_GERIBILDIRIM #10).

### 2.6 Glow / bloom
- Çok yarıçaplı (3–5 katman, her biri öncekinin ~2 katı) Gauss toplamı; eşik yumuşak diz; renkli ışık; lineer-ışık toplama [T; Deep Glow'un çalışma biçimi, doğrulanmadı].
- Parlak küçük kaynaklardan yayılmalı; geniş beyaz yüzeylerde "sütlü" görüntü olmamalı (bizim geri bildirim [Ö: EDITOR_GERIBILDIRIM #4]).
- Vuruşa bağlı: şiddet zarfı 1–3 kare yükselir, 150–400 ms söner.

### 2.7 Impact frame (darbe çerçevesi)
- 1–3 kare: yüksek kontrast siyah-beyaz ya da renkli ters (invert), çoğunlukla çizgi/kenar çıkarmayla (edges) veya eşik (threshold) [T].
- Şu kısımlar kaynaksız: AMV topluluğu ayrıntıları aranamadı (forum okunamadı).

### 2.8 Hız rampası
- Eğri: normal → 0.1–0.3x (yavaşla) → 2–4x (hızlan) → normal; geçişler Bézier [K: CapCut 0.1x–10x].
- Yavaşta **optik akış / kare ara değerleme** (blending tüyleme yapar) [K: Adobe, Digital Production].
- Hız artınca sinematik hareket bulanıklığı (örnekleme açısı 180° ≈ kare süresinin yarısı) [T].
- Vuruş işaretleri (beat) ile eğri düğümleri hizalanır.

### 2.9 Renk düzeni
- Futbol/anime: yüksek kontrast, doygun renk, gölge teal – açık ton turuncu (split toning), siyah derin, parlaklık patlatılmış [Ö: §8 fiction0fixer, soğuk çelik-teal; v10 teal-turuncu].
- Araçlar: eğri (curves), lift/gamma/gain, .cube LUT; tek düzen tüm edit'e [K: Hollyland; Ö: EDITOR_GERIBILDIRIM #9].

### 2.10 Flicker / strobe
- 8–15 Hz, açık/kapalı çarpık, yalnız 0.3–1 s boyunca; tavan sınırlı; kullanıcıya uyarı [T+K: WCAG notu].

### 2.11 Glitch
- Yatay şerit kayması (20–120 px) + kanal ayrımı + 2–4 kare kesikli desen değişimi (her kare yeni tohum) + ara kare tekrarı [T].
- Desen **kare başına değişmeli**, sürekli akmamalı; bizimki (glitchslice/blockglitch) `speed` desen/sn ile bunu yapıyor.

---

## 3. Bizimkilerle karşılaştırma

Satır numaraları `C:\Proje\MyProject.Effects\BuiltIn\` altındadır.

**shake** (`shake.sksl:22–28`)
- Var: x/y ofset, zarf (attack 40 ms, decay 300 ms, exp, satır 8), zarfla ölçek-büyütme.
- **Eksik:** (1) dönme yok (ayrı `rotshake` var, ikisi birleşmiyor); (2) **sinüs** (satır 24–25): iki sinüs periyodik; karakteri "düzensiz" yapmak için 1.37 oranı kullanılmış ama kare hızıyla (30 fps) 14 Hz örneklendiğinde neredeyse sabit desen tekrarı → "titreme" yerine "salınım"; (3) **hareket bulanıklığı yok**; (4) ölçek büyütme (satır 27) zarfla birlikte **nefes alma** yapar (görüntü büyüyüp küçülür); sabit ölçekle "ayna kenar" tercih edilir; (5) tohum yok (uSeed bildirilmemiş) → her örnek aynı yolu izler; (6) tepe ilk karede değil: `sin(0)=0` olduğundan x ofseti t=0'da sıfırdan başlar, vuruş "yumuşak" hissedilir; (7) hafif sarsıntı için 3–6 Hz sürüklenme bileşeni yok. 
- Yanlış değil: frekans 1–40, genlik 0–80, 1080p birimi uygun.

**rotshake** (`rotshake.sksl:21–28`): yalnız dönme, saf sinüs, 14 Hz, kenar **clamp** (satır 26–27) = köşelerde kenar pikselinin uzaması (leke). Ölçek büyütme yok.

**wiggle** (`wiggle.sksl`): gürültü tabanlı, tohumlu, konum+dönme (iyi). Ama `speed` en çok 5 Hz (hit-shake için yetmez), zarf 200/2000/400 ms (uzun), bulanıklık yok. Sarsıntı presetinin temeli olabilir.

**zoompunch** (`zoompunch.sksl:27–31`): ölçek 1+scale·env; ease-out üstel; bulanıklık yok, aşırı atış yok, dönme yok. max 0.5 yeter. Attack 30 ms uygun.

**bounce** (`bounce.sksl:22–27`): yalnız dikey kayma, sönümlü yay (iyi), kenar clamp.

**flash** (`flash.sksl`): güçlü (lineer-ışık, sıcaklık rampası, şekil). Attack 33 ms, decay 250 ms (satır 9) = hedefle uyumlu. Eksik: ışık süpürmesi yönlü şekil yok (yalnız "Yatay şerit" sabit); `[Ö] v14` ışık süpürmesi.

**strobe** (`strobe.sksl`): iyi; 1–30 Hz, `intensityMax 1`; uyarı yok.

**rgbsplit** (`rgbsplit.sksl:24–31`): yalnız yönlü, 3 örnek, zarf smooth 40/60/350 (satır 8). `chromaradial` radyal (iyi). Eksik: ikisinin birleşimi, hareket yönüne bağlama, green kanal payı, kayma-% birimi (px 1080p kullanılıyor, iyi).

**motionblur** (`motionblur.sksl:20–28`): **12 örnek**, doğrusal kutu. 200 px uzunlukta adım ≈18 px → bantlama/hayalet. Örnek sayısı uzunluğa göre artmalı ya da sapma eklenmeli. Maliyet: örnek başına ≈15 ms@1080p (CLAUDE.md) → 12 örnek ≈ 180 ms; GPU yolu kullanıcıya açık mı bilmiyorum (doğrulanmadı).

**zoomblur** (`zoomblur.sksl:27–33`): 12 örnek; `strength 0.25` → uzak pikselde ~240 px çizgi / 11 adım ≈ 22 px → bantlama. Aynı sorun.

**whip** (`Transitions\whip.sksl:44–49`): **6 örnek**; `blurLen 0.3` × 1080 = 324 px, adım ~54 px → bulanıklık yerine 6 hayalet kopya. Kesme anında tepe hız doğru (q² ve q·boy, satır 34–36, iyi tasarım). Kayma 0.6·boy; ölçek, kromatik kayma yok; süre 400 ms doğrusal.

**zoomin** (`zoomin.sksl:27–40`): ölçek yalnız 1→1.5 (AEJuice ~2.5); bulanıklık **2 örnek** (satır 33, 39) = çift hayalet; ve `mix(a,b,t)` (satır 40) = çapraz geçiş (dissolve), yani tepe bulanıklıkta sert kesme değil; edit kitlesi sert kesmeyi bulanıklığın altında yapıyor [Ö: fade neredeyse yok].

**push** (`push.sksl:30–33`): hiç bulanıklık yok; "ucuz" görünür; whip ile aynı mantıkla bulanıklık eklenmeli.

**glitch geçişi** (`glitch.sksl`): 18 adım/geçiş, dilim+RGB (iyi); desen "titreyen". Yeterli.

**glow** (`glow.sksl`): çok geçişli (eşik→dar/geniş Gauss→halo→toplam), lineer ışık: **iyi**, Deep Glow benzeri. Eksik: "yalnız küçük kaynaklar" seçeneği ve vuruşa bağlı zarf (zaten `setModulator` var). Zarf 300/5000/300 (uzun tutma).

**colorgrade** (`colorgrade.sksl:20–25`): parlaklık/kontrast/doygunluk; kontrast gama uzayında 0.5 etrafında. Eksik: eğriler, lift/gamma/gain, LUT, teal-orange split-tone (sc_tritone/duotone ile yaklaşık). Siyah-beyaz önayarı var (`doygunluk 0`, iyi).

**Efekt dosyalarını okumadım (yalnız adlar):** blockglitch, glitchslice, vhs, filmgrain, lightleak, speedlines, radialburst, posterize, halftone, invert, vignette, letterbox. Bu efektlerle ilgili iddialarım [T]'dir.

### "Bizde hiç yok ama çok kullanılıyor" listesi
1. **Hareket bulanıklığı ile sarsıntı/zoom birleşimi** (tek efekt altında) — yok.
2. **Dönme+konum+ölçek birleşik, gürültü tabanlı sarsıntı seti** (S_Shake türü: Normal/Twitchy/Jumpy önayarları) — yok (`wiggle` yakın).
3. **Ayna kenar (Mirror Edges) / Motion Tile** — kenarlar clamp ya da siyah; ayna yansıma modu yok. `mirror` simetri efektidir, kenar modu değil.
4. **Optik akışla yumuşak ağır çekim** — `SpeedRamps.cs` rampa eğrisi var; kare ara değerleme (blend/optik akış) var mı bilmiyorum, **kodda bulamadım/doğrulanmadı** (`VideoClipSource.cs` içinde "blend/optical" araması boş).
5. **Impact frame** (1–3 karelik eşik/ters/çizgi çerçevesi) — hazır önayar yok (edges+threshold+invert elle birleştirilir).
6. **Kare dondurma + çizim titremesi** — `freezeFrame` komutu var (git geçmişi G71).
7. **Hareket yönüne bağlı RGB kayması**, ışık süpürmesi geçişi, anamorfik çizgi — EDITOR_GERIBILDIRIM #4.
8. **Eğri/LUT** — EDITOR_GERIBILDIRIM #9.
9. **Beat-otomatik "velocity önayarı"** (CapCut'ın Flash/Retro Zoom/Blur Shake); bizde `setModulator`+`applySpeedRamp` var ama tek komutla paket yok.

---

## 4. Nasıl deneriz (A/B önerisi)

### 4.1 Referansı ölçmek (hızlı, ücretsiz)
1. Kısa klibi (2–3 s) PNG dizisi yap: `ffmpeg -i ref.mp4 -vf scale=-1:540 ref_%04d.png`.
2. **Kare kare küresel hareket:** OpenCV `cv2.phaseCorrelate` (ya da `calcOpticalFlowFarneback` ortalaması) ardışık karelerde (dx,dy); **dönme** için ECC/`estimateAffinePartial2D` açısı; **ölçek** aynı affin matrisinden.
3. Tepe genlik = `max(|dx|,|dy|)` (px, 1080p'ye ölçekle); **tepe zamanı** = vuruşun (ses patlaması) ± kare; **sönüm süresi** = genlik %10'a düşene kadar kare/fps. Spektrum: dx(t) FFT → baskın frekans Hz.
4. **Bulanıklık:** karelerin Laplace varyansı (keskinlik) sarsıntı karelerinde ne kadar düşüyor.
5. **Kenar:** sarsıntı karesinde köşe siyah piksel oranı (siyah kenar var mı).
6. **Flaş:** kare ortalama parlaklığı (0–255) zaman serisi: tepe karesi, kaç karede söndüğü.
7. Aynısını 10–20 referans klip için yap, **medyan ± dörtlü aralık** al; "iyi" = medyan ± IQR.
8. İlk yerel veri: `tiktok_analiz\analiz.py` zaten kare farkı ve kesme hesabı yapıyor [Ö], genişletilebilir.

### 4.2 Bizimkini ölçmek
- vfxcli ile sabit bir test videosu (gradyan+dama deseni, ya da gerçek bir kare) üzerine efekt ekle; PNG dizisi render et (`render --png` benzeri; komut adı doğrulanmadı) → aynı §4.1 betiğiyle ölç.
- Belirlenimlilik: iki render bayt bayt aynı mı (CLAUDE.md kuralı).
- Hız: 1080p kare başına süre (EffectsSandbox kapısı 100 ms; motionblur/zoomblur HeavyByDesign 250 ms).

### 4.3 Çekirdek efekt başına A/B

| Efekt | A | B | "Mükemmel" kabul ölçütü |
|---|---|---|---|
| **shake** | mevcut | gürültü + dönme + ölçek + hareket bulanıklığı + ayna kenar, 3 stil | tepe ≤1 kare; sönüm 150–400 ms; baskın frekans 10–20 Hz + 2–4 Hz bileşen; kenar siyah oranı 0; **kör test: 10 kişi/20 çift, B tercih ≥%70** |
| **zoompunch** | mevcut | + yay aşma + zoom bulanıklığı tepe karelerinde | tepe ölçek 1.08–1.25; 2–6 karede tepe; kare başına bulanıklık uzunluğu ∝ hız |
| **flash** | mevcut | + yönlü süpürme şekli | tepe 1 kare; sönüm 3–8 kare; tavan <%100 ışık; (zaten güçlü) |
| **rgbsplit** | mevcut | hareket yönü + radyal birleşik | kayma %0.3–1.5 genişlik; ≤6 karede toparlanma |
| **whip/push/zoomin** | 6/0/2 örnek | 24–32 örnek (ya da rastgele sapma) + kromatik kayma + ölçek | **hayalet kopya yok**: bulanıklık profilinin (çizgi boyunca yoğunluk) basamak sayısı = 0 (düz gradyan görüntüde ardışık basamak ölçülür); süre 250–500 ms; kesme tepede |
| **glow** | mevcut | "yalnız küçük kaynak" modu | geniş beyaz alanlarda parlaklık artışı <%5; kaynak çevresi 2–3 oktav yayılma |
| **motionblur/zoomblur** | 12 örnek | uzunluğa uyarlı örnek (≥ L/4 px) | 200 px uzunlukta basamak yok; süre ≤250 ms |
| **speed ramp** | mevcut | + optik akış kare ara değerleme | 0.2x'te kare tekrarı/tüylenme (kare farkı varyansı) azalır; tek test: klibi 4x yavaşlat, ardışık kare farkı dağılımı düzgünlük |
| **colorgrade** | mevcut | + curves/LUT/teal-orange | referans edit'in histogramı (gölge/vurgu a-b ortalaması) ±küçük sapma; hedef: "sıcak/soğuk" ayrımı |

Genel kapı: (1) belirlenimli, (2) süre bütçesi, (3) **2–3 kişilik "bunu bir edit'ten çıkarılan bir şey sanır mısın" körleme testi**.
Öğrenci kalite hedefi: "TikTok edit kıyas klibi ile yan yana, aynı müzik, aynı sahne" — 5 sn'lik 3 sahne; A: bizim, B: TikTok referansının kaynak klibi + bizim efekt.

---

## 5. Önerilen ilk iyileştirme dalgası

1. **Sarsıntı v2** (shake): gürültü tabanlı konum+dönme+ölçek; tohum; hareket bulanıklığı (hız yönünde, 8–16 örnek); ayna/yansıma kenar; stiller Normal/Twitchy/Jumpy/Deprem; tepe karesi vuruşta.
2. **Bulanıklık kalitesi**: motionblur/zoomblur/whip/zoomin'de örnek sayısı uzunluğa göre uyarlı + zoomin ölçek ~2.5 + sert kesmeli ve push'a bulanıklık (en görünür "ucuz" kusur).
3. **Kenar modu**: tüm kamera-benzeri efektlerde (shake, bounce, rotshake, wiggle, whip, push) clamp yerine ayna/yansıma (ortak `_prelude` yardımcısı).
4. **Impact frame + yönlü ışık süpürmesi + anamorfik çizgi** (yeni küçük efektler).
5. **Optik akış / kare ara değerleme** (hız rampası altyapısına; önce var mı yok mu kontrol).
6. **Ölçüm altyapısı**: §4.1 betiği + tek komutla "A/B karşılaştırma" (referans PNG dizisi vs bizim).

---

## 6. Doğrulanamayanlar

- Niş sıralaması ve "sıklık" (§1) [T]; yalnız kısmi destek: yerel ölçümler + Hollyland/CapCut rehberleri.
- Bütün "iyi sürüm" sayıları, S_Shake/AEJuice dışında [T].
- Reddit r/AfterEffects, AMV forum, YouTube eğitim özetleri: erişilemedi; Alight Motion önayar adları bulunamadı.
- Deep Glow'un iç yapısı, Twixtor render süresi (tek bir test: 17 kat), CC Lens: doğrulanmadı.
- Bizde kare ara değerleme olup olmadığı (kodda bulunamadı, kesin değil); GPU ile süre.
- 12 listelenen efektin kodunu (blockglitch… letterbox) okumadım.

## Kaynaklar
- Boris FX S_Shake belgesi: https://borisfx.com/documentation/sapphire/ae/shake/
- Boris FX shake eğitimi: https://borisfx.com/blog/shake-effect-after-effects-tutorial/
- School of Motion: https://www.schoolofmotion.com/blog/how-to-simulate-camera-shake-adobe-after-effects
- AEJuice zoom blur geçişi: https://aejuice.com/blog/how-to-create-a-smooth-zoom-blur-transition-in-after-effects/
- CapCut velocity: https://www.capcut.com/resource/how-to-do-velocity-on-capcut
- Hollyland spor edit: https://store.hollyland.com/blogs/creator-hub/make-sports-edits-on-capcut
- Digital Production (optik akış karşılaştırması): https://digitalproduction.com/2024/04/12/the-discovery-of-slowness/
- Adobe yavaş çekim: https://www.adobe.com/learn/premiere-pro/web/slow-motion
- Yerel: `C:\Herself\_PLANLAMA\OGRENME_TIKTOK_EDIT.md`, `EDITOR_GERIBILDIRIM.md`
