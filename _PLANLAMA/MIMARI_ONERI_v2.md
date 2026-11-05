# Mimari önerisi v2 — "efekt editörü"nden gerçek video editörüne (2026-10-28 taslak; **2026-10-30 öğrenci onayladı → K-033, sıra §8**)

> Kaynaklar: öğrencinin istekleri (EKSIKLER_2026-10-28.md + 28 Ekim mesajı), mevcut kod (ProjectDocument v1, ItemInspector, ana menü),
> yaygın editörlerin modeli (CapCut, Premiere, DaVinci Resolve, After Effects, Kdenlive/MLT, OpenTimelineIO). Dış kaynak kodu/kopyası yok; yalnız kavramlar.

## 1. Teşhis: neden bu kadar şey eksik?

Bugünkü `ProjectDocument` v1 bilinçli olarak dar tasarlandı (M1 = "efekt odaklı"):
- **Tek medya** (`media`), tek "effects" izi; efekt öğesi = kod + başlangıç + zarf + sabit parametreler.
- Video **klip** değil: kesilemez, taşınamaz, döndürülemez; ikinci video konacak yer yok.
- Parametre **sabit sayı**: keyframe yok (biçimde yer var, motor okumuyor).
- **Ses yok**: dışa aktarma kaynağın sesini kopyalıyor; ses izi, seviye, üretilmiş ses konacak yer yok.
- Tuval = videonun kendisi: 9:16 / 1:1 çıktı, kenar boşluğu, konum yok.

Öğrencinin istediklerinin hepsi (kes, yön, ikinci video + hareket, maske, keyframe, zamanlayıcı, matematik ses, Fourier şekil, kombo efekt) **aynı kök
değişikliğe** dayanıyor: belgenin "zaman çizgisi = izler + klipler + animasyonlu özellikler" modeline geçmesi. Tek tek yamamak her özellikte modeli
bozar; önce model, sonra özellikler.

## 2. Önerilen belge modeli: ProjectDocument v2 (şema 2, v1'den otomatik yükseltme)

OpenTimelineIO/MLT'nin ortak fikri: **zaman çizgisi = izler yığını; iz = sıralı klipler; klip = kaynağın bir aralığı + dönüşüm + efektler.**

```json
{ "schemaVersion": 2, "fps": "30/1",
  "canvas": { "width": 1080, "height": 1920, "background": "#000000" },        // 9:16 / 16:9 / 1:1 seçilebilir
  "media": [ { "id": "md_1", "kind": "video", "path": "...kopya.mp4", "sourcePath": "...orijinal.mp4", "durationMs": 16946, "width": 478, "height": 850 },
             { "id": "md_2", "kind": "audio", "path": "...müzik.m4a" } ],
  "tracks": [
    { "id": "trk_v1", "kind": "video", "items": [
        { "id": "cl_1", "media": "md_1", "startMs": 0, "inMs": 1200, "outMs": 6400, "speed": 1,
          "transform": { "x": 0.5, "y": 0.5, "scale": 1, "rotationDeg": 0, "flipH": false, "flipV": false, "opacity": 1,
                         "crop": { "l": 0, "t": 0, "r": 0, "b": 0 } },
          "volume": 1, "fadeInMs": 0, "fadeOutMs": 300,
          "effects": [ /* yalnız BU klibe uygulanan efektler (aynı EffectItem biçimi) */ ],
          "mask": null } ] },
    { "id": "trk_v2", "kind": "video", "items": [ /* üstteki video: PiP, sürüklenebilir */ ] },
    { "id": "trk_fx1", "kind": "effects", "items": [ /* bugünkü efekt öğeleri: altındaki HER ŞEYE uygulanır (ayar katmanı) */ ] },
    { "id": "trk_a1", "kind": "audio", "items": [ { "id": "au_1", "media": "md_2", "startMs": 0, "inMs": 0, "outMs": 30000, "volume": 0.6 },
                                                  { "id": "au_2", "synth": { "preset": "whoosh", "seed": 77, "durationMs": 400 }, "startMs": 3200 } ] },
    { "id": "trk_t1", "kind": "text", "items": [ { "id": "tx_1", "text": "00:{countdown}", "startMs": 0, "durationMs": 5000, "style": { } } ] } ],
  "markers": [ ], "idCounters": { } }
```

Temel kurallar (K-021 devam eder: kalıcı metin kimliği, tamsayı ms, 0–1 konum, `schemaVersion` + yükseltme):
- **Animasyonlu özellik (keyframe):** sayı olan HER alan (`params.*`, `transform.*`, `volume`, `intensity`, `mix`, maske boyutu) şu ikisinden biri:
  `12` ya da `{ "keys": [ { "tMs": 0, "v": 0, "ease": "smooth" }, { "tMs": 500, "v": 40 } ] }` — `tMs` öğenin kendi başlangıcına göre.
  Motorda tek bir `Animatable` değerlendiricisi (doğrusal/yumuşak/basamak/bounce; zarfın eğrileriyle aynı fonksiyonlar). **Zarf (K-010) kalır**: zarf =
  "genel güç eğrisi" kısayolu, keyframe = tek bir parametrenin eğrisi. İkisi çarpılır.
- **Ayar katmanı (effects izi):** bugünkü davranış aynen korunur (efekt altındaki tüm görüntüye). **Klip efekti:** yalnız o klibe (ikinci videoya flaş, ana videoya değil).
- **Maske:** efekt öğesinde ya da klipte `mask: { shape: "rect|ellipse|path|fourier", x, y, w, h, feather, invert }` (hepsi animasyonlu). Motor:
  `sonuç = mix(girdi, efektli, maske(p))` — tek ek shader; SDF şekilleri prelude'da zaten var.
- **Tuval:** çıktı boyutu videodan bağımsız; klipler `transform` ile tuvale yerleşir (dikey video yatay tuvalde ortada, ya da tersi; "doldur/sığdır" düğmesi).
- **Yükseltme v1 → v2:** `media` → `media[0]` + tek klip (0…süre), `effects` izi aynen → eski projeler ve vfxcli/MCP dosyaları açılmaya devam eder.

### Motor (Engine) parçaları
| Parça | Ne yapar | Not |
|---|---|---|
| `Timeline` sorguları | t anında hangi klipler/öğeler etkin, hangi kaynak karesi (in + (t−start)·speed) | Belirlenimli, saf fonksiyon |
| `Compositor` | Tuvali temizle → video izleri alttan üste: kare oku → klip efektleri → maske → dönüşüm (Skia matrisi) → opaklıkla bindir → efekt izleri (ayar katmanı) → yazı | Bugünkü EffectChain içinde kullanılır. Her klip için ayrı FrameReader (oynatıcıda önbellekli) |
| `AudioMixer` | Ses kliplerini + video seslerini + üretilmiş sesi PCM'de toplar (seviye, fade, keyframe) | Önizleme: G35'in waveOut çıkışı. Dışa aktarma: ffmpeg'e ikinci boru girdisi (bugünkü "sesi kopyala" yerine) |
| `Synth` (matematik ses) | Belirlenimli ses üreteci: osilatörler (sin/kare/testere/gürültü) + **Fourier toplamı** (harmonik genlikleri) + perde kayması + zarf + basit filtre, tohumlu | jsfxr/"sfxr" fikri; preset JSON. Görüntü efekti ile aynı zarf (K-010) → "paket = görüntü + ses" |
| Yeni komutlar | `addClip`, `splitAt`, `trimClip`, `moveClip`, `setTransform`, `setKeyframe`/`removeKeyframe`, `setMask`, `addAudio`, `addSynth`, `setCanvas`, `groupItems` | Hepsi komut kaydında (LLM/MCP/vfxcli bedava alır), geri al aynı |

Hız gerçeği (ölçülmüş: CPU Skia 1080p): iki 1080p video + 3 efekt önizlemede ağır olur. Önizleme zaten 480p; gerekirse ileride Skia GPU (OpenGL) — mimari buna engel değil.

## 3. "Birkaç efekt tek efekt olsun" (flash + shake + rgb) — Kombo

Bugün bunun adı **Paket** ve çalışıyor (Paketlerim'de presetleri gecikmeleriyle topla → tek hareketle bırak). Eksik olan iki şey:
1. **Aralık seçme aracı** (öğrencinin fikri): zaman çizgisinde fareyle bir bölge çiz (ya da Shift ile öğeleri seç) → sağ tık **"Kombo olarak kaydet"** →
   aradaki tüm efekt öğeleri, birbirine göre gecikmeleri, parametreleri ve keyframe'leriyle tek kayıt olur. Kütüphanede tek kart, bırakınca hepsi gelir.
2. **Zaman çizgisinde tek çubuk:** bırakılan kombo bir **grup** olarak görünsün (tek çubuk, çift tıkla açılır/kapanır, birlikte taşınır/uzatılır;
   "Grubu çöz" ile ayrı öğeler). Belgede `group: { id, label, items: [...] }`.
Ad önerisi: kullanıcıya "Paket" yerine **"Kombo"** (oyunlardaki gibi: birkaç vuruş tek hamle). DB tablosu aynı kalır (Packs); yalnız arayüz adı.
Ayrıca Kombo'ya **ses** de girebilir (whoosh + flash + shake): M3'teki "paket = görüntü + ses" fikri böylece doğal yerine oturur.

## 4. Arayüz önerileri (öğrencinin 28 Ekim geri bildirimi)

| Konu | Bugün | Öneri |
|---|---|---|
| Oynat / ses / tam ekran düğmeleri | Metin ("Oynat", "Tam ekran") | **Simge** düğmeleri (▶ / ❚❚, hoparlör, ⛶) + üstüne gelince ipucu ("Tam ekran (F)"). Windows 10/11'deki "Segoe Fluent Icons" / "Segoe MDL2 Assets" yazı tipi simgeleri: dosya/telif yok, temaya göre renk. Kit'e `IconButton` |
| Şiddet, karışım, başlangıç, tohum, parametreler | Sayı kutuları + ok düğmeleri | **Kaydırma alanı (scrub slider):** satırın tamamı kaydırıcı; ad solda, değer içinde; sürükle = değiştir, Shift = ince ayar, çift tık = yaz, sağ tık = varsayılana dön (Blender/Figma/CapCut tarzı). Parlaklık ve ses kaydırıcısı gibi rahat |
| Ne işe yaradığını görmek | Yok | Her parametrenin yanında **"▷ Göster"** düğmesi: değeri 2 sn'de en küçükten en büyüğe ve geri otomatik süpürür, önizleme canlı oynar; tekrar basınca durur ve eski değere döner. Efekt başlığında "efekti döngüde oynat" (zarf baştan sona) |
| Zarf | Sayılar + grafik | Grafikteki noktaları **sürükle** (yükseliş/tutma/sönüm), eğri seçimi simgelerle |
| Keyframe | Yok | Her kaydırıcının yanında **◆**: bas = o anda anahtar kare; zaman çizgisindeki çubuğun üstünde küçük elmaslar; iki elmas arası değer yumuşak geçer |
| Adlar | Şiddet / Karışım / Tohum | "Güç", "Görünürlük %", "Rastgelelik (zar 🎲)" ve tohum "Gelişmiş" altında |

## 5. Ana ekran: Presetlerim / Efektlerim / Paketlerim ayrı mı, tek mi?

Öneri: **tek "Kütüphanem" penceresi** (sekmeler: Efektler · Ayarlar(preset) · Kombolar · Sesler) + ana ekranda **Projelerim** (son projeler kartları,
"Yeni proje" büyük düğme) — CapCut'ın açılışı gibi. Neden: üç ayrı pencere aynı kavramın parçaları (efekt → ayarlanmış efekt → efekt dizisi);
editörün solundaki kütüphane paneli de zaten tek yerde üçünü gösteriyor. **CRUD kaybolmaz** (hocanın istediği): ekle/listele/düzenle/sil her sekmede
aynen; yalnız tek pencerede. Ana menü düğmeleri: Projelerim · Kütüphanem · Video Editörü (yeni proje) · Görünüm · (Admin: Kullanıcılar, Denetim kaydı).

## 6. Araştırma: başka neler eksik? (yaygın editörlerde olup bizde olmayan)

| Alan | Özellik | Öncelik önerisi |
|---|---|---|
| Düzenleme | Çoklu seçim, kopyala/yapıştır, dalgalı silme (ripple: boşluğu kapat), hız + geri sarma + dondur, geçişler (çapraz geçiş, kaydırma) | P1 |
| Yazı | Başlık/yazı katmanı, **zamanlayıcı/geri sayım** yazısı (`{countdown}`), alt yazı (SRT içe aktar) | P1 |
| Renk | LUT (.cube), chroma key (yeşil perde) — maske altyapısıyla aynı | P2 |
| Ses | Müzik izi, seviye/fade, **vuruşa yapıştırma** (ses enerji tepeleri → kombo'yu her vuruşa koy), gürültü azaltma (ffmpeg `afftdn`) | P1–P2 |
| Akıllı | Sahne kesmesi (var: vfxcli) editöre düğme; titreşim giderme (ffmpeg `vidstab`); otomatik altyazı (yerel Whisper modeli — "3 GB indirdiğim" bu olabilir mi?) | P2 |
| Çıktı | Hazır çıktılar (TikTok 9:16, YouTube 16:9, Instagram 1:1), kapak karesi seçimi | P1 (tuvalle birlikte) |
| Güvenlik/rol | 4 haneli PIN (proje/kombo kilidi; hash+tuz), roller (Ses tasarımcısı: yalnız ses/synth; Editör: video) | P2 |
| Öğrenme | Fourier şekil efekti (çember zinciri bir şekli çizer: kalp, yıldız, imza) + aynı katsayılarla ses; "formül ne yapıyor" paneli | P1 (öğrencinin hedefi) |
| Altyapı | Skia GPU önizleme; proxy (var: çalışma kopyası); çökme kurtarma (var: G26) | P2 |

## 6b. Kamera (öğrenci, 2026-10-28: "kamera, kamera kontrol de olmalı")

Sanal kamera = **tuvalin tamamına uygulanan, keyframe'li dönüşüm** (her klibin kendi transform'unun üstünde bir katman). Belgede:
`"camera": { "x": 0.5, "y": 0.5, "zoom": 1, "rotationDeg": 0, "shake": { "amp": 0, "freq": 8, "seed": 1 } }` — hepsi Animatable.
- **Kaydır / yakınlaş / döndür** (Ken Burns: fotoğrafta yavaş yaklaşma), **bir noktayı takip et** (keyframe'lerle), **kamera sarsıntısı** (bugünkü shake efektinin
  kamera düzeyindeki hâli: tüm katmanlar birlikte sarsılır), yumuşak hareket eğrileri (zarfın eğrileriyle aynı).
- Önizlemede **kamera çerçevesi tutamakları**: çerçeveyi sürükle/ölçekle → o anda keyframe.
- Sonra (M3): **2.5D paralaks** — her video/yazı izine `depth` (derinlik); kamera kayınca yakın katman çok, uzak katman az kayar (CapCut/AE "3D katman"ın
  basit hâli; gerçek 3D yok). Compositor'da tek ek: katmanın kaydırması = kamera kaydırması × (1/derinlik).
Dalga B'deki Compositor bunu doğrudan içerir (kamera = son matris); ayrı motor gerekmez.

## 6c. Dış kaynaklar (açık kaynak) ve VFX Factory — ne alınabilir?

Kural (K-012, K-005): yalnız **öğrencinin kendi** üretimi ya da **izin veren lisanslı** (MIT/BSD/Apache/Unlicense/CC0) kaynak; dosyada `source` + `license`
alanı ve README'de teşekkür. GPL kodu projeye KOPYALANMAZ (yalnız fikir). ShaderToy varsayılanı CC BY-NC-SA → yalnız lisansı açıkça izinli olanlar.

| Kaynak | Ne | Lisans (dosya bazında doğrula) | Bize faydası |
|---|---|---|---|
| **halfof8/patterngen-oss** (öğrenci önerdi) | TypeScript + React + Canvas 2D; başlıkların çevresine tohumlu (seed) yerleştirilen hareketli desen/nokta/kare dolguları; yoğunluk, yakınlık, kademe (stagger), ızgara, tema; PNG dizisi çıktı | MIT | **Kod doğrudan alınmaz** (dil/çizim farklı) ama **fikir çok uygun**: "Hareketli desen" ışık/overlay efekti ailesi (SkSL'de ızgara + tohumlu yerleştirme + kademe gecikmesi), yazı katmanının çevresine otomatik desen. Yoğunluk/yakınlık/kademe parametre adlarını aynen kullanabiliriz |
| **shaders.com** (shader-effects-inc/shaders) | 200 WebGPU efekt bileşeni (ayar, bulanıklık, bozma, stil, doku/desen, şekil, geçiş) | bileşenler MIT; sitedeki preset/koleksiyon/Pro içerik MIT DEĞİL | TypeScript DSL → WGSL; elle SkSL'e taşınır (G52). Geçişler, maske şekilleri, eksik ayarlar, arka plan desenleri |
| **gl-transitions** (doğrulandı 2026-11-03) | 168 GLSL geçiş | 166 MIT + 2 BSD (dosya başına) | **G53 geçişler**: G33 dönüştürücüsüyle doğrudan (iki girdi `from`/`to`); G43'ün geçiş modeli şart |
| **pixijs/filters** | 37 filtre (adjustment, bloom, ascii, bevel, bulge-pinch, color-map, crt, cross-hatch, dot, glitch, glow, godray, kawase-blur, old-film, outline, reflection, shockwave, tilt-shift, twist…) | MIT | GLSL (.frag) → G33 ile; G33 test seti + kütüphane |
| **three.js examples/jsm/shaders** | ~50 son işlem shader'ı (bleach bypass, color correction, dot screen, film, halftone, kaleido, sobel, technicolor, toon, digital glitch…) | MIT | GLSL → G33; 3B/derinlik isteyenler (SSAO, SSR, DOF) uygun değil |
| **evanw/glfx.js** | ~20 fotoğraf filtresi (curves, denoise, unsharp, vibrance, lens blur, ink, edge work, hexagonal pixelate, perspective) | MIT | GLSL → G33 |
| **pmndrs/postprocessing** | ~33 efekt (bloom, chromatic aberration, glitch, god rays, LUT 1D/3D, lens distortion, shock wave, tone mapping…) | Zlib (izinli) | GLSL → G33; LUT efekti renk derecelendirmede değerli |
| **gre/bezier-easing** | cubic-bezier çözücü (CSS ile aynı) | MIT | **G50** özel Bezier eğrisi: algoritma C#'a taşınır |
| **glslify/glsl-easings** | Penner eğrileri GLSL | MIT | **G50** ~30 hazır eğri |
| **chr15m/jsfxr** | oyun ses efekti üreteci | Unlicense | Synth (matematik ses, sonra) |
| **tsparticles** | parçacık hazır ayarları (havai fişek, konfeti, kar…) | MIT | Parçacık overlay'leri için parametre/fikir (G51 fabrikası) |
| **motion-canvas**, **theatre.js** | kodla animasyon, zaman çizgisi/keyframe arayüzü | MIT, Apache-2.0 (çekirdek) | Fikir: keyframe/eğri editörü (G43, G50) |
| **Babylon.js** post-process | son işlem shader'ları | Apache-2.0 (NOTICE gerekir) | İkincil kaynak |
| ✗ **lygia** (lisans: Prosperity/Patron), **remotion** (şirketlere ücretli), **easings.net** (GPL-3.0) | — | kısıtlı | Yalnız fikir; kod ALINMAZ |
| gl-transitions (eski satır) | ~100 GLSL geçiş efekti (çapraz geçiş, silme, zoom…) | çoğu MIT (her dosyada yazar/lisans) | Geçişler (B9) — G33 dönüştürücüsüyle SkSL'e; çift girdi (`from`, `to`) motor desteği gerekir |
| hg_sdf (Mercury) | SDF şekil/işlem kütüphanesi | MIT | Maske şekilleri, ışık efektleri (prelude'a seçme fonksiyonlar) |
| Ashima/stegu webgl-noise | simplex/perlin gürültü | MIT | `noise2`'den hızlı/güzel gürültü (wiggle, heathaze, lightleak hız sorunu) — ölçülmeli |
| sfxr / jsfxr | oyun ses efekti üreteci (osilatör + zarf + perde kayması) | MIT / Unlicense (sürüme göre) | **Matematik ses (Synth)** için parametre kümesi ve algoritma fikri; C#'a yeniden yazılır |
| Motion Canvas | kodla hareketli grafik (TS) | MIT | Keyframe/eğri (easing) adları, "sahne = kod" fikri — fikir |
| Kdenlive / MLT, Olive, Shotcut | açık kaynak editörler | GPL | **Yalnız fikir** (zaman çizgisi davranışları, kısayollar) — kod alınmaz |
| LYGIA | büyük shader kütüphanesi | Prosperity + Patron (ticari olmayan kullanım koşullu) | Dikkat: okul projesi için uygun olabilir ama dağıtımda koşul var → önce sor |
| **VFX Factory** (öğrencinin kendi projesi) | flaş/halka overlay'leri, SDF şekiller, paket JSON'u, dalga × zarf | öğrencinin | **Doğrudan alınabilir** (öğrencinin üretimi): şekil fonksiyonları → prelude/efekt, overlay'ler → ışık efektleri, paket şeması → Kombo içe aktarma (F-012). Dış referans materyaller (Unity dokuları, indirilmiş GIF'ler) hâlâ GİRMEZ |

VFX Factory'den gelecek bilgi/kod geldiğinde: BM önce lisans/köken kontrolü + mimariye nereye oturduğu (efekt mi, prelude mu, Synth mı, Kombo mu) → görev.

## 7. Önerilen sıra (az sayıda worker, sırayla)

| Dalga | Görevler | Paralel mi |
|---|---|---|
| **A — model** | **G37 ProjectDocument v2** (şema 2 + v1 yükseltme + Animatable + klip/medya havuzu/tuval/ses izi/grup/maske alanları + yeni komutlar; render YOK) ‖ **G38 kit: IconButton + ScrubSlider + "Göster" süpürmesi + sürüklenebilir zarf** (UI kontrolleri; modelden bağımsız, bugünkü panele takılır) | 2 worker |
| **B — motor** | **G39 Compositor** (çok klip, dönüşüm, tuval, klip efekti, maske, keyframe değerlendirme) → **G40 AudioMixer + Synth** (önizleme + dışa aktarma sesi) | sırayla |
| **C — zaman çizgisi** | **G41 TimelineView v2** (video/ses izleri, kes S, kırp, taşı, ikinci video sürükle-bırak, aralık seçme → Kombo, grup çubuğu, keyframe elmasları) ‖ **G42 önizlemede dönüşüm tutamakları** (ikinci videoyu ekranda sürükle/ölçekle/döndür) | 2 worker |
| **D — özellikler** | Fourier efekti + Fourier ses · yazı/zamanlayıcı · Kütüphanem + Projelerim ana ekranı · PIN/roller · GLSL (G33'ü bitir) | konuya göre |

Her dalganın sonunda BM strict check + **gerçek fareyle** elle deneme (G35 dersi) + commit.

## 8. Onaylanan sıra ve ekler (2026-10-30, K-033) — §7'nin yerine geçer

Öğrencinin ek değerlendirmesi (anlama katmanı, yapay zekâ katmanları, mimari riskler, kurgu, VFX Factory yöntemleri) işlendi. **Aralık sunumuna kadar:** v2 + kes/kırp +
keyframe + ışık efektleri düzeltmesi (lineer uzay, sıcaklık rampası) + yazı/ses + MCP ile canlı yapay zekâ demosu ("her vuruşa flaş + sarsıntı, 9:16"). Gerisi sonra.

| Dalga | Görevler (en fazla 3 worker) |
|---|---|
| **A — model + sağlamlık** | **G37** ProjectDocument v2 (medya havuzu, klip, tuval, ses/yazı izi, grup, maske, kamera alanları, Animatable + değerlendirici, Timeline sorguları, yeni komutlar, v1→v2; render YOK) ‖ **G38** kit (IconButton, ScrubSlider, "Göster" süpürmesi, sürüklenebilir zarf; Oynat/ses/tam ekran simge) ‖ **G39** A2 ffmpeg çıkış kodu (P0) + sandbox'lara bilerek-boz |
| **B — motor** (4 alt adım, en fazla 2 worker) | **B1:** **G40** Compositor ‖ **G49** Projelerim + Kaydet (bitiyor). **B2:** **G54** GPU çizim (Skia OpenGL; kare GPU'da kalır: bir kez yükle, zincir + compositor GPU'da, bir kez indir; önizleme doğrudan ekrana; GPU yoksa otomatik CPU; testler/altın kareler CPU; dışa aktarmada "tam doğru (CPU)" seçeneği; zayıf makine kapısı Intel UHD + E-core; K-038) ‖ **G50** eğri kütüphanesi + zarf v2 (K-037). **B3:** **G41** ışık efektleri v2 + prelude (VFX Factory; tamsayı hash = GPU/CPU tutarlı; tam sRGB lineer) ‖ **G33** GLSL dönüştürücü + ilk parti (K-036). **B4:** **G42** AudioMixer |
| **C — kurgu** (K-041: B4 = G42 ‖ **G57-A** efekt biçimi v3; C1 = G43 ‖ G44; C2 = **G57-B** tuval tutamakları + katman denetçisi (G48 yerine) ‖ G45; sonra G51 ‖ G52) | **G43** TimelineView v2 (**medya ekle: ikinci video + görsel/PNG**, kes S, kırp, taşı, keyframe elmasları + denetçide ◆, aralık seç → Kombo, grup) ‖ **G44** yazı izi + kelime kelime altyazı çizimi ‖ **G45** analiz katmanı v1 (`analysis.json`: vuruş/onset, ses tepeleri, sessizlik, LUFS, sahne kesmesi) → **G48** önizlemede dönüşüm tutamakları (ikinci videoyu sürükle/ölçekle/döndür) + kamera kontrolü + maske arayüzü (G43'ten sonra; K-035) ‖ **G51** efekt fabrikası: shader tekniklerinden KENDİ efektlerimiz (K-037) ‖ **G52** shaders.com taşıma, 1. parti ~40 (MIT; ayar/bozma/stil/maske şekli; geçişler G43 sonrası 2. parti) |
| **D — sunum** | **G46** niyet komutları (vuruşa yapıştır, sessizliği kes, altyazı stili, şablon doldur) + MCP doğrulama (kare şeridi, dalga görüntüsü, `checkProject`: saniyede >3 flaş, −14 LUFS) + platform hazır ayarları + güvenli alan ‖ **G47** Kütüphanem (K-032) → demo provası ‖ **G53** geçişler: gl-transitions 168 (MIT/BSD) G33 dönüştürücüsüyle + G43'ün klip arası geçiş modeli |
| **Sonra** | Whisper kelime zamanlı döküm (whisper.cpp + çok dilli model; indirme öğrencinin kararı), yüz/önemli bölge takibi, şablonlar, hız rampası arayüzü, Synth + Fourier şekil/ses (öğrenci: "bakarız, dursun"; K-035), PIN/roller, GPU önizleme, scrub proxy (tüm-kare 480p), LUT/chroma, uygulama içi asistan |

**Ekler:**
- **Anlama katmanı:** içe aktarmada bir kez, çalışma kopyasının yanında `analysis.json` (schemaVersion, ms). Yapay zekâ videoyu bununla "anlar"; niyet komutları buradan okur.
- **Yapay zekâ katmanları:** temel komutlar (var) → niyet komutları (temel komutlardan tek `Batch` = tek geri al) → doğrulama (MCP görüntü araçları + `checkProject`). Uygulama içi asistan ileride aynı komut katmanını kullanır.
- **Mimari kararlar (K-033):** (1) dışa aktarma CPU'da ve kanonik (altın kareler); GPU yalnız önizleme, ölçülürse, sunumdan sonra. (2) netstandard2.0: Dalga B öncesi BM denemesi, sonra karar. (3) DAL soyutlanmaz; kural: SQL Server'a özgü özellik (stored procedure, T-SQL'e özgü sözdizimi) eklenmez → ileride SQLite yolu açık. (4) Işık efektleri (add/screen) lineer uzayda toplanır + yumuşak tavan `c/(1+k·c)`.
- **VFX Factory yöntemleri:** efekt varsayılanları referans videoyla ölçülür (tahminle konanlar denetlenir); her sandbox'ta en az bir bilerek-boz kontrolü; efekt fabrikası (parametrik aile → tohumla çeşit → insan seçer); yeni tuzak aynı gün CLAUDE.md'ye.
- **KAPANDI (2026-11-03, öğrenci):** "zamanlayıcı" = **keyframe ve mantığı** (bir değerin zamana göre değişmesi). Motor G37 ✅, çizim G40 ✅, eğriler G50 (B2), arayüz G43 (elmaslar + denetçide ◆).

---

## 9. Node Video karşılaştırması ve yeni fikirler (2026-11-04, öğrencinin 20 ekran görüntüsü)

### 9.1 CapCut / Node Video varken neden bizimki? (dürüst konum)
Onlarla **geniş kapsamda** yarışmıyoruz: şablon pazarı, müzik kütüphanesi, telefon, otomatik altyazı, topluluk → onlar kazanır.
Bizim **dar ama gerçek** avantajlarımız (sunumda bunlar anlatılır):
1. **Yapay zekâ ile kurgu (asıl fark):** proje düz metin (JSON), her işlem bir komut, `vfxcli` + MCP var → "her vuruşa flaş + sarsıntı, 9:16 yap" cümlesini bir LLM uygular, `describe` ile sonucu okur. CapCut/Node Video'da bu yok (kapalı biçim, yalnız parmakla).
2. **Efekt = okunabilir formül:** her efekt tek `.sksl` dosyası, "gözle ne yapar" yorumlu; kullanıcı kendi efektini yazar, ShaderToy/GLSL'den alır (G33), paket olarak paylaşır. Kapalı uygulamada efekti göremez, değiştiremezsin → **öğrenme aracı**.
3. **Belirlenimli + çevrimdışı + ücretsiz:** aynı girdi = bayt bayt aynı çıktı; filigran, abonelik, hesap bulutu yok; video bilgisayardan çıkmaz.
4. **Zayıf PC'de çalışır** (Intel UHD hedefi, CPU yolu ölçülü); Node Video telefona, CapCut güçlü PC'ye göre.
5. **Çeşit + stil + zar (G57):** uğraşmak istemeyene tek tık, isteyene her sayı.

→ Sunum cümlesi: *"Kapalı bir uygulamanın düğmelerine değil, formüllere ve yapay zekâya açık bir video efekt motoru."*

### 9.2 Node Video kategorileri ↔ bizde ne var
| Kategori (Node Video) | Bizde | Eksik olup değer taşıyan |
|---|---|---|
| Lighten (Glow, Soft Glow, Light Rays, Rays, Bling, LightSweep, Light Trail, Saber, Flare) | flash, strobe, lightleak, shockring, sparks | **Glow/bloom** (en çok kullanılan efekt), ışık huzmesi (god rays), Bling (parlak noktaya yıldız), LightSweep (çapraz parlama geçişi) |
| Blur (Gaussian, Directional, Spin, Lens, Shape, Cross, Ray…) | zoomblur, motionblur | Gaussian / yön / dönme bulanıklığı → **çok geçişli** gerekir (9.3-A) |
| Distort (Tunnel, Polar, Split, Perspective, Voronoi, Squeeze, Stretch Segment, Wave Warp…) | swirl, bulge, ripple, fisheye, mirror, wave, heathaze | tünel, kutupsal koordinat, kaleydoskop/bölme, perspektif, Voronoi, şerit uzatma (hepsi tek geçiş, ucuz) |
| Nature (Snow, Rain, Fire Flies, Frost, Cracked Glass, Droplets, Water Reflection, Fire…) | sparks Kar çeşidi | yağmur, ateş böceği, buzlanma, kırık cam, damla, su yansıması (tek geçiş, prosedürel) |
| Displacement (Displacement Map, Hexagon, LED, Brick, Tile Shift/Rotate, Dissolve, Luma Fade…) | pixelate, halftone | altıgen/LED/tuğla mozaik, karo kaydırma, çözülme; **Displacement Map ikinci girdi ister** (9.3-D) |
| Glitch (Pixel Sort, Wave/Line/Jump/Wind/Prism Glitch) | blockglitch, digitalnoise, vhs | **blockglitch'e `@choice` çeşit** olarak (yeni efekt değil) |
| Stylize (Old Film, Old TV, Find Edges, Motion Tile, Bump Map, Page Curl, Glass, Plastic, 8bit…) | vhs, crt, filmgrain, emboss, sketch, dither, posterize | eski film (çizik + titreme), kenar bulma, karo tekrarı, keskinleştirme |
| 3D (Phone, Coin, Sphere, Cube, Cylinder, Glass Sphere…) + Fracture/Shatter | — | videoyu küre/silindir/küp üstüne (ışın izlemeli tek geçiş) → **sonra** |
| RGB (RGB Displacement/Blur/Shift/Radial, Prism) | rgbsplit | **rgbsplit'e `@choice` çeşit** (Işınsal, Prizma) |
| Fill (Procedural: caustics, fluid, smoke, fractal noise · Pattern: gradient, 4 renk, radial rays, grid, checker, stripes, dots, speed line · Lens Flare ×15 · Audio Visualization) | speedlines (efekt olarak) | **üretici katman** (9.3-B): girdisiz katman; Lens Flare 15 → tek efekt + 15 stil |
| Effect > Time (Echo, TimeWarpRGB, Time Slice, Time Displacement, Posterize Time) | — | **kare geçmişi** (9.3-C): yankı/iz, kanal başına zaman, kare düşürme |
| Effect (Blending, Layer Styles, Audio Spectrum, Blob Tracer) | blend (G57-B) | katman stili (kontur, gölge, dış parlama — alfa ister), ses spektrumu (9.3-E) |
| Time (Time Remap, Speed Ramp) | hız keyframe'i (şema 2) | hız rampası arayüzü (zaten "Sonra" listesinde) |
| Tracker (Motion, Stabilizer, 3D Camera) | — | ertelendi (G57 "sonra"), aynen kalır |
| CC (Color Grading, Basic, RGB Curves, HSL Curve, Unsharp, CAS, LUT, Tritone, Film Print, 2-Strip) | colorgrade, exposure, tint, duotone, mono | **RGB eğrileri** (G50 eğri düzenleyicisini yeniden kullanır), keskinleştirme (5 örnek, ucuz), tritone, film baskısı → stil olarak; LUT (.cube) sonra |
| 2D Animation (Puppet Pin, Liquify, Mesh Warp, Move Along Path) | keyframe (G37) | **yol boyunca hareket** (konum keyframe'lerinin eğri yolu, G57-B tutamaklarıyla); puppet/liquify sonra |
| Düğüm grafiği (Root → Video → +) | efekt zinciri + Kombo | düğüm grafiği YAPMIYORUZ (Aralık'a sığmaz; zincir + Kombo yeter) |

### 9.3 Mimariye eklenecek yetenekler (tek efekt değil, efekt AİLESİ açanlar)
- **A. Çok geçişli efekt (`passes`):** efekt üst bilgisinde geçiş listesi; ara doku yarım/çeyrek çözünürlükte. Glow/bloom = parlak kısmı ayır → küçült (1/2, 1/4, 1/8) → bulanıklaştır → büyütüp topla. Küçük dokuda çalıştığı için CPU'da da ucuz. Gaussian/yön bulanıklığı ve ışık huzmesi kalitesi buradan gelir. Belirlenimli (sabit sıra). → **G58**
- **B. Üretici katman (`generator`):** kaynağı olmayan katman = boş tuvalde çalışan efekt + G57-B `blend`. Gradyan, desenler, lens parlaması, prosedürel duman/su, hız çizgileri katman olarak. → **G59** (G43 medya ekleme + G57-B blend'den sonra)
- **C. Kare geçmişi (`@history N`):** efekt son N kareyi (N ≤ 8; önizlemede düşük çözünürlük) doku olarak okur → yankı/iz, TimeWarpRGB. Kare düşürme (posterize time) en ucuzu: yalnız zamanı yuvarlar, geçmiş gerekmez. Dışa aktarmada kaynaktan yeniden üretilir → belirlenimli. Bellek 1080p × 8 = 66 MB → kapı. → **G61**
- **D. İkinci girdi (`@input layer`):** efekt başka bir katmanı doku olarak okur → displacement map, luma/track matte, "videoyu yazının içine koy". → **G62**
- **E. Modülatör (parametre ← sinyal):** herhangi bir sayı parametresi bir sinyale bağlanır: ses düzeyi, vuruş zarfı (G45 `analysis.json`), LFO (sin/kare/testere), tohumlu gürültü; `amount` + aralık. Ses spektrumu çubukları bunun üstüne üretici katman. Demodaki "her vuruşa flaş"ın genel hâli; CapCut'ta çok sınırlı → **farkımızı büyütür**. → **G60** (G45'ten sonra)
- **F. Çeşitle katla, çoğaltma:** Node Video'daki ~300 öğenin çoğu aynı efektin çeşidi. Kural: yeni dosya yerine mevcut efekte `@choice` çeşidi + `styles` (G57-A biçimi). Lens Flare 15 → 1 efekt + 15 stil; Glitch 7 → blockglitch çeşitleri; RGB 5 → rgbsplit çeşitleri.

### 9.4 G51 efekt fabrikası listesine eklenenler (tek geçiş, yeni mimari gerektirmez)
- Bozma: tünel, kutupsal koordinat, kaleydoskop, perspektif, Voronoi, şerit uzatma.
- Doğa: yağmur, ateş böceği, buzlanma, kırık cam, damla, su yansıması.
- Mozaik: altıgen, LED, tuğla, karo kaydırma/döndürme, çözülme.
- Stil: eski film, kenar bulma, karo tekrarı, keskinleştirme. Renk: RGB eğrileri, tritone, film baskısı stilleri.
- Çeşit: blockglitch (dalga/çizgi/zıplama/rüzgâr/prizma), rgbsplit (ışınsal/prizma); ışık: Bling, LightSweep.
- Her biri hız kapısı (CPU 1080p ≤ 100 ms) + "gözle ne yapar" yorumu ile.

### 9.5 Sıra (Aralık'a ne sığar — öğrenci ONAYLADI 2026-11-04, K-042)
Mevcut sıra değişmez (C1 G43 ‖ G44 → C2 G57-B ‖ G45 → G51 ‖ G52 → D). Aralık'a **eklenmesi önerilen** yalnız üçü (görünür, ucuz):
1. **G58 glow/bloom (çok geçişli)** — G51 ile aynı dalgada; ışık ailesinin eksik halkası.
2. **G60 modülatör** — G45'ten hemen sonra, G46 niyet komutlarından önce; demonun yapay zekâ + ses bölümünü güçlendirir.
3. **G59 üretici katman** — G57-B'den sonra, zaman kalırsa; lens parlaması + gradyan + desenler.

**Sonra:** G61 kare geçmişi, G62 ikinci girdi, 3D şekiller, izleyici/sabitleyici, puppet/liquify, LUT, düğüm grafiği.

### 9.6 Karışım ve arka plan kaldırma (öğrenci, 2026-11-04: "GLSL'den ekledim, oldu; ama karıştırma ve arka plan kaldırma olmadığı için pek kullanılmadı")
**Teşhis:** motor efekt başına `blend` biliyor (normal/add/screen/multiply) ama bu **efektin üst bilgisinde sabit**; kullanıcı değiştiremez. ShaderToy'dan gelen efektlerin çoğu görüntüyü baştan çizer (`normal`) → videonun tamamını kaplar. Denetçide "Karışım %" (Mix) var ama yalnız saydamlık; mod seçimi yok.
- **Karışım (Aralık, G57-B'ye eklenir — BM, G57-A bittikten sonra G57-B promptuna yazacak):** efekt örneğine kullanıcı `blend` seçimi (öğe alanı, yalnız varsayılandan farklıysa yazılır): normal · ekran · topla · çarp · bindir · yumuşak ışık · koyulaştır · açıklaştır + mevcut Karışım %. Klipteki `blend` ile aynı liste ve aynı lineer toplama kuralı. GLSL dönüştürücü (G33) girdiyi hiç okumayan shader'ı "üretici" sayıp varsayılanı `screen` önerir.
- **Arka plan kaldırma v1 — renk anahtarı (Aralık, G63 — öğrenci ONAYLADI 2026-11-04, K-042):** yalnız yeşil değil, **herhangi bir renk**: anahtar rengi (1) renk kutusundan, (2) önizlemeden damlalıkla tıklayarak ya da (3) **Otomatik** — karenin kenar şeridindeki piksellerin en sık rengi (zemin genelde kenardadır; aynı kare + aynı ayar = aynı renk, belirlenimli). Uzaklık YCbCr uzayında: renk farkı (Cb,Cr) + parlaklık farkı (Y) ayrı ağırlıklı → doygun zemin (yeşil, mavi, kırmızı) renk farkıyla, **siyah/beyaz/gri zemin parlaklık farkıyla** ayrılır (siyahın tonu olmadığı için yalnız renk uzaklığı yetmez). Parametreler: tolerans, kenar yumuşaklığı, taşma bastırma (kenara sızan zemin rengini nötrle), ters çevir, "maskeyi göster" (siyah-beyaz önizleme). Tek geçiş SkSL, ucuz. Çıktı alfası Compositor'da alttaki katmanla birleşir (G57-B blend + G43 ikinci video sonrası).
- **Arka plan kaldırma v2 — yapay zekâ ile kişi ayırma (Aralık sonrası ya da en sona):** ONNX Runtime + küçük bir kişi ayırma modeli (lisansı MIT/Apache olan seçilir; model indirmesi öğrencinin kararı). Maske içe aktarmada bir kez, düşük çözünürlükte hesaplanıp önbelleğe yazılır (`analysis.json` gibi) → önizleme ve dışa aktarma aynı maskeyi kullanır = belirlenimli. CPU'da kare başına onlarca ms; uzun video dakikalar sürer → ilerleme çubuğu.
- **Doku (öğrenci, 2026-11-05: "doku falan mantıklı olmaz mı, güzellik katabilir") — EVET, yeni mimari gerektirmez:** doku = görüntünün üstüne bir karışım moduyla binen desen (film greni, toz/çizik, kâğıt, ışık sızıntısı, bokeh, grunge). İki yol: (1) **prosedürel doku** = formülle üretilen efekt (gürültü, çizik, kâğıt lifi; telifsiz, belirlenimli, projenin "matematikle efekt" ruhuna uygun) → G51 listesine: kâğıt, toz + çizik, bokeh, grunge, ızgara/halftone doku; (2) **dosya doku** = kullanıcının kendi PNG/videosu: G43 "Medya ekle" + G57-B klip `blend` (ekran/çarp/bindir) + Karışım % ile hemen olur; ileride yerleşik bir CC0 doku paketi (lisans kontrollü). Üretici katman (G59) prosedürel dokuyu katman olarak da verir.

### 9.7 BM önerileri (2026-11-05, öğrenci: "bunları da yaz, unutmayalım") — EKSIKLER C34–C43
- **G64 "editör güvenliği + görünürlük" (Aralık, küçük, tek worker):** otomatik kaydetme + çökme kurtarma (C34), önce/sonra perdesi (C35), geçmiş paneli + komut kutusu (C38); zaman kalırsa efekt maliyet rozeti (C36). Yeri: G57-B'den sonra, G44 ile ya da hemen ardından (EditorForm/PreviewView sahipliği G57-B bitince boşalır).
- Mıknatıslı ana iz (C37): G43-b'nin dalgalı silmesinin üstüne G43-c ya da G57-B içinde, zaman kalırsa.
- Vuruşa yapıştırma (C41) G45/G46'ya, platform hazır ayarları + güvenli alan (C42) G46'ya eklendi. Sonra: formülü göster (C39), LUT (C40, öne alınabilir), ilk açılış sağlık kontrolü (C43).

