# ARAŞTIRMA

> İncelenecek kaynaklar, lisans notları ve teknik bulgular. Bir madde doğrulanınca ✅, doğrulanmamışsa ⚠️.
> Araştırma görevleri de worker'a verilebilir (ör. "G-R01: gl-transitions lisansını ve formatını incele").

---

## 1. Açık kaynak video editörleri — "nasıl yapmışlar?"

Amaç **kod çalmak değil, mimariyi anlamak**: kare hattı, zaman çizgisi veri modeli, efekt/filtre modeli, önbellek.

| Proje | Dil | Neden bakmalı | Bakılacak yer | Lisans ⚠️ |
|---|---|---|---|---|
| **Shotcut** | C++/Qt | MLT çatısı üzerinde; filtre = parametre + keyframe modeli, GLSL filtreleri | filtre arayüzü (QML), MLT servisleri | GPL-3 |
| **MLT Framework** | C | Shotcut/Kdenlive'ın motoru: producer → filter → consumer hattı. **Bizim kare hattımızın büyük kardeşi** | `framework/mlt_*.h` kavramları | LGPL-2.1 |
| **Kdenlive** | C++/Qt | Çok izli zaman çizgisi, efekt yığını, efekt XML tanımları (şemadan otomatik UI!) | `data/effects/*.xml` | GPL-2/3 |
| **Olive Editor** | C++/Qt | **Düğüm tabanlı** efekt sistemi, GPU, modern mimari (F-007 için) | node sistemi | GPL-3 |
| **OpenShot / libopenshot** | C++/Python | Basit zaman çizgisi modeli, keyframe eğrileri (Bezier) | `Clip`, `Keyframe`, `Timeline` sınıfları | LGPL-3 (lib) |
| **Natron** | C++ | Nuke benzeri düğüm compositing, OpenFX eklentileri | düğüm grafiği, roto | GPL-2 |
| **Blender VSE + Compositor** | C/C++/Python | Strip modeli + düğüm compositor | — | GPL |
| **Godot Movie Maker** | C++ | Öğrencinin örnek aldığı "kare kare, gerçek zamandan bağımsız" yazım | `movie_writer` | MIT |

**Öğrenilecek ortak kavramlar** (Faz 2–3'te işimize yarar):
- *Producer → Filter → Consumer* hattı (MLT). Bizde: `FrameReader → EffectChain → FrameWriter/Preview`.
- *Keyframe + interpolasyon* (OpenShot). Bizde şimdilik zarf formülü yeterli; keyframe ileride.
- *Efekt tanımı = XML/JSON şema → otomatik UI* (Kdenlive). **K-005 kararımızı destekliyor.**
- *Önbellek (frame cache)*: geri sarmada kareyi tekrar çözmemek için LRU önbellek.

### Tersine mühendislik hakkında (öğrencinin sorusu)
- Açık kaynak kodu okumak **tamamen serbest** ve en verimli yol; yukarıdaki projeler CapCut'ın yaptığı her şeyin
  mimarisini zaten açıkça gösteriyor.
- Kapalı kaynak uygulamaları (CapCut, Alight Motion) **dışarıdan gözlemlemek** serbest: arayüzü kullanmak, efektin
  kareler üzerindeki etkisini incelemek, "bu efekt nasıl bir formülle yapılmış olabilir?" diye yeniden üretmek.
  Buna "temiz oda" yeniden üretimi denir ve meşrudur.
- İkili dosyaları (exe/apk) **açıp söküp incelemek** çoğu kullanım sözleşmesinde yasaktır ve bize ek bilgi de
  getirmez. **Gerek yok, yapmıyoruz.** Açık kaynak + gözlem + matematik yeter.

## 2. Hazır efekt / shader kaynakları (F-005)

| Kaynak | Ne | Uygunluk | Lisans ⚠️ |
|---|---|---|---|
| **gl-transitions** | ~100 GLSL geçiş efekti, tek fonksiyon formatı, parametreli | Geçişler için birebir (Faz 3). Format çok sade → SkSL'e dönüştürmek kolay | Çoğu MIT (her dosyada yazar/lisans var, tek tek kontrol) |
| **ISF (Interactive Shader Format, VIDVOX)** | GLSL + JSON başlık (parametreler) — **K-005 formatımızın ilham kaynağı** | Filtre/generatör efektleri; JSON → bizim şemaya kolay map | Dosya bazında değişir, kontrol |
| **ShaderToy** | Dev örnek arşivi | Öğrenme için mükemmel; doğrudan kopyalama için **dikkat** | Varsayılan CC BY-NC-SA 3.0 (ticari değil + aynı lisans) → okul projesi OK, ama atıf şart |
| **The Book of Shaders** | Öğretici kitap (noise, shaping functions, desenler) | **Öğrenme kaynağı #1** | Kitap telifli, örnek kodlar ayrı |
| **LYGIA** | Büyük shader fonksiyon kütüphanesi (noise, blur, renk) | Yapı taşı fonksiyonlar | Çift lisans (Prosperity / Patron) — okul için kontrol et |
| **Inigo Quilez makaleleri** | Gürültü, SDF, mesafe fonksiyonları | Matematik temeli | Makale; kod parçaları MIT ağırlıklı |
| **Öğrencinin yan projesi** | Efekt üretici | Kütüphaneyi besleyebilir — çıktı formatı K-005 şemasına uydurulmalı | Bizim |

**Kural:** Kütüphaneye giren her efektin `EffectDefinitions` kaydına kaynağı ve lisansı not edilir
(ileride `SourceUrl`, `License` sütunları — Faz 2).

## 3. SkSL ↔ GLSL farkları (dönüştürücü ve öğrenme için)

| GLSL (ShaderToy) | SkSL (Skia) |
|---|---|
| `vec2/vec3/vec4` | `float2/float3/float4` (`half*` düşük hassasiyet) |
| `void mainImage(out vec4 c, in vec2 fragCoord)` | `half4 main(float2 p)` → **dönüş değeri** renk |
| `texture(iChannel0, uv)` (uv 0–1) | `image.eval(p)` (**p piksel koordinatı**) |
| `iResolution`, `iTime` | bizim `uResolution`, `uTime` |
| `fract, mix, smoothstep, sin…` | aynı |
| Döngü sınırı serbest | Döngüler **sabit sınırlı** olmalı (`for (int i = 0; i < 8; i++)`) |
| `uniform sampler2D` | `uniform shader` |

Not: SkSL'de koordinat **piksel** cinsinden, Y aşağı doğru artar. uv gerekiyorsa `float2 uv = p / uResolution;`.

**Dönüştürücü tuzakları:** ShaderToy'da `fragCoord` de pikseldir ama **Y yukarı** doğru artar → `p.y = uResolution.y - p.y`.
Çok geçişli ShaderToy efektleri (Buffer A/B…) tek geçişe çevrilemez → "çevrilemez" diye işaretle. `iMouse`, `iChannel` sesleri desteklenmez.

## 4. Teknik bulgular (spike'lar)

### B-001 · Video hattı spike — 2026-10-21 ✅
Kod: `deneme_kodu/PipelineSpike.cs`. net48 konsol + SkiaSharp 3.116.1 + ffmpeg 8.1.
- ffmpeg `testsrc2` → `rawvideo bgra` pipe → `SKBitmap` → SkSL (shake+RGB kayma+vinyet+flash tek shader) →
  pipe → `libx264` mp4. 60/60 kare doğru yazıldı.
- Süre (yalnızca efekt, CPU): **480p ≈ 9.7 ms/kare**, **1080p ≈ 102 ms/kare**.
- **Tuzak:** net48'de `StandardInput` ilk yazımda UTF-8 BOM ekler → ffmpeg "Packet too small (3)" hatası,
  kareler 3 bayt kayar. Çözüm: `Console.InputEncoding = new UTF8Encoding(false);` süreç başlatmadan önce.
- `SKRuntimeEffect.CreateShader(kod, out hata)` derleme hatasını metin olarak verir → F-003 editörü için hata gösterimi hazır.

### B-002 · Parametre işaretleri + prelude spike — 2026-10-22 ✅
- `_prelude.sksl` (31 satır: hash12, noise2, rotate2, sdCircle, sdRing, sdBox, luma) + efekt kodu birlikte derlendi.
- `uniform half3 color;` → `builder.Uniforms["color"] = new float[]{r,g,b}` çalışıyor.
- Hata biçimi `error: 34: unknown identifier 'undefinedVar'` → 34 − 31 = kullanıcının 3. satırı. Düzeltme güvenilir.
- `uFrame`/`uSeed` + `hash12` ile gren derlendi ve çalıştı.

### B-003 · Tek dosya efekt + çözünürlük + builder ömrü spike — 2026-10-22 ✅
- `/*{ JSON }*/` üst bilgi kodda kalarak derleniyor; hata satırı − prelude (31) = **dosyadaki satır** (üst bilgi dahil). Skia tek hatada
  birden çok `error: N:` satırı verebilir.
- Prelude `\n` ile bitmezse son yorum satırı kullanıcının `/*{`'sını yutar → derleme bozulur. Motor sonuna `\n` eklemeli.
- **Tuzak:** `SKRuntimeShaderBuilder` dispose edilince bağlı `SKRuntimeEffect` de yok oluyor; sonraki kullanımda
  `AccessViolationException` (yakalanamaz, süreç ölür). Çözüm: efekt başına tek builder, ömür boyu tekrar kullan; yalnız `Build()`
  çıktısı dispose edilir. 300 karede bellek sabit (~100 MB).
- Çözünürlük: 1080p render küçültülüp 480p render ile karşılaştırıldı (shake 12 px): `@unit px` ölçekli fark **0.6**, ölçeksiz **14–17**.
- Sunucu harmanlaması `Turkish_CI_AS`: `LIKE '[a-z]%'` büyük harf ve `ş`'yi de kabul eder → `COLLATE Latin1_General_BIN` gerekli.

### B-005 · Video girdi tuzakları spike — 2026-10-22 ✅ (ayrıntı ve önlemler: RISKLER.md)
- **Rotasyon:** `-display_rotation 90` ile dikey video: ffprobe `width=1280,height=720` + `rotation=90`; ffmpeg varsayılan çözme 720×1280.
  `scale=854:480` ile okununca kare 854×480'e **ezilir** (hata yok). → `VideoInfo.DisplayWidth/Height`.
- **SAR:** 720×480 + `setsar=32/27` → DAR 16:9; görüntü genişliği 853,3.
- **Atlama:** GOP 300 (10 sn), 640×360: `-ss 5.0` girişten önce → 127 ms ve tam okumanın 150. karesiyle **bayt bayt aynı**
  (`-ss` önce/sonra, fps filtresi olsun olmasın hepsi aynı). İlk ölçümdeki fark `dd`'nin pipe'tan kısa okumasıydı.
- **HDR:** gyan 8.1.2 full build'de `zscale`, `tonemap`, `libplacebo` var. Sentetik HLG renk testi anlamlı sonuç vermedi
  (kod değeri ≠ gerçek sahne ışığı) → **gerçek telefon HDR klibiyle** doğrulanacak.
- **Türkçe yol:** `çekim_ğüşİ.mp4` ffprobe'a .NET Process ile hem varsayılan hem UTF-8 kodlamayla sorunsuz (bu makinede).
- **A/V senkron testi:** t=1.000'de beyaz kare + bip; rawvideo pipe → x264 + `-c:a copy` sonrası ses−görüntü farkı **0.0026 sn**.
- `SkiaSharp.Views.WindowsForms` 3.116.1 nuspec: `.NETFramework4.6.2` grubu var → R-01 büyük ölçüde kapandı.

### B-004 · Yapay zekâ erişimi araştırması — 2026-10-22 ✅
- Resmî MCP C# SDK (`ModelContextProtocol` 2.3.0) **netstandard2.0** içeriyor → net48'den kullanılabilir (NuGet nuspec'ten doğrulandı).
- Ajanla kullanılan editörlerin ortak deseni: komut listesini keşfet → tek/toplu çalıştır → kare render ile doğrula; UI'sız mod +
  çalışan uygulamaya köprü. Zaman için tamsayı birim + saniye takma adları (kayma olmasın). → K-020, K-021.
- OpenTimelineIO: JSON, her nesnede şema+sürüm (`"OTIO_SCHEMA": "Clip.1"`), paylaşılan referans yok (tekrar eden öğe = tam kopya),
  zaman `RationalTime {value, rate}`. Adlarımızı buna yakın tuttuk; ileride dışa aktarma kolay.

### B-006 · "Makine yavaşladı" değil: Windows güç kısma (EcoQoS) — 2026-10-22 ✅
- Belirti: yeniden başlatma sonrası 1080p render 56 → 450 ms/kare; 720p normal; değerler koşudan koşuya 50–300 ms oynuyor. BM önce "makine yavaş modda"
  dedi — **yanlıştı**; öğrenci "bilgisayar aynı durumda" diye itiraz etti, ölçümle doğrulandı.
- Ölçüm (scratch bench, Renderer.RenderFrame, shake): boyut taraması 1280x720…2048x1024 → aynı süreçte birkaç saniye sonra her boyut ~7,5 kat yavaşlıyor
  (1800x1012 ilk ölçüm 18 ms, ikinci 136 ms). P-çekirdeklere bağlayınca 3,5 kat, E-çekirdeklerde daha erken. İşlemci boşta %109 performans (kısılmamış).
  Yanında WMI örnekleyici çalışırken baştan sona hızlı (10 ms/Mpx). Süreç `SetProcessInformation(ProcessPowerThrottling, ControlMask=EXECUTION_SPEED,
  StateMask=0)` ile kısmadan çıkınca: **1080p 20,7 ms, sabit** (aynı anda normal koşu 159 ms).
- Sonuç: Windows 11, penceresiz/arka plan, tek iş parçacığı yoğun süreçleri verimlilik moduna alıyor. Etkilenenler: tüm *Sandbox konsolları, vfxcli,
  ffmpeg çocukları ve kullanıcı başka pencereye geçince editörün dışa aktarması. Önlem → G19 (RISKLER D8).
- Ders: hız sorunu "makine" diye geçiştirilmez; boyut/zaman taraması + çekirdek bağlama + kontrollü A/B ile kök neden bulunur.

## 5. VFX Factory'den gelen dersler (2026-10-21, kardeş projenin başmühendisinden)

**Zamanlama** (K-010 zarf standardının kaynağı):
- "Hızlı başla, yavaş bit." Tepe **0 ms'de değil, 33–67 ms'de** (1–2 kare). Anında tepe yapay hissettirir.
- Kısa evreler; efekt "yerinde soğur" (konumu kaymadan söner).
- Shake ve flash eğrileri bu kurallarla kurulursa profesyonel hissettirir.

**Renk** (glow / ışık efektleri):
- Yüksek parlaklık + ton eşleme, turuncuyu **soluk bej**e çevirir → parlak ışıkta doygunluğu koru.
- Işık rampasının alt ucunu **sarı** tut; yoksa koyu zeminde **bordo hale** çıkar.
- "Uca doğru sönen ışık": ışık şekillerinin kenarı yumuşak ve içten dışa azalan olmalı (sert kenar ucuz görünür).

**Overlay:** Işık öğeleri siyah zemin + add/screen; alfa gerekmez (K-011).

**Süreç:** Uzun belge ve her işte kanıt ritüeli en büyük israftı → K-013. Hedefleri sayı + referans görüntüyle ver;
belirsiz hedef = 3 tur düzeltme.

**Mühendislik:** Belirlenimlilik testi (aynı girdi → bayt bayt aynı çıktı) en güvenilir kontrol → S-006, G05/G11.

## 6. Araştırılacaklar listesi

- [~] R-01: `SkiaSharp.Views.WindowsForms` 3.116.1 net48'de `SKControl` çalışıyor mu? — paket net462 içeriyor (B-005); çalışma G16'da doğrulanacak
- [ ] R-02: Alfa kanallı dışa aktarma için en uygun ffmpeg biçimi (PNG dizisi / `libvpx-vp9 -pix_fmt yuva420p` / `qtrle` / `prores_ks 4444`) — Faz 3, yalnız opak öğeler için (ışık öğeleri alfasız, K-011)
- [ ] R-09: SkSL'de add/screen karışımı: `SKBlendMode.Plus` / `SKBlendMode.Screen` ile overlay karesini çizmek yeterli mi? — Faz 2
- [ ] R-10: VFX Factory `shapes.glsl` → SkSL çevirisi, 3 şekille dene — Faz 2
- [ ] R-03: gl-transitions formatı → SkSL otomatik dönüştürme ne kadar mümkün? (5 örnekle dene) — Faz 2–3
- [ ] R-04: ISF JSON başlığı → bizim ParamSchemaJson eşlemesi — Faz 2
- [x] R-05: `-ss` girdi öncesi hem hızlı hem kare-tam (ffmpeg ≥ 2.1; B-005'te ölçüldü)
- [ ] R-06: NAudio ile sentez + ffmpeg ile ses/görüntü birleştirme (`-i video -i ses.wav -c:v copy -c:a aac`) — Faz 4
- [ ] R-07: Kdenlive efekt XML'leri ve MLT filtre parametre modeli — şemamızı zenginleştirmek için (renk, nokta, enum tipleri)
- [ ] R-08: Hocanın kılavuz metni (S-002) — "Kılavuz Madde N" atıfları
