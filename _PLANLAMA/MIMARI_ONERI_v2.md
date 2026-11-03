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
| **B — motor** (3 alt adım, en fazla 2 worker) | **B1:** **G40** Compositor (çok klip, **görsel/PNG klibi**, dönüşüm, tuval, keyframe, klip efekti, maske, kamera matrisi, **ışık lineer uzayda toplanır**) ‖ **G49** Projelerim + CapCut tarzı kaydetme (K-035). **B2:** **G41** ışık efektleri v2 + prelude (VFX Factory) ‖ **G50** eğri kütüphanesi + zarf v2 (yükseliş/tutma/sönüm ayrı eğri, ~30 hazır eğri + özel Bezier; keyframe ile ortak; K-037). **B3:** **G33** GLSL dönüştürücü + 29 MIT/CC0 ShaderToy + pixi-filters/three.js/glfx/postprocessing'den seçilmiş ilk parti (test seti) + "GLSL yapıştır" ekranı (K-036) ‖ **G42** AudioMixer (ses izi, seviye/fade, dışa aktarma miksajı) |
| **C — kurgu** | **G43** TimelineView v2 (**medya ekle: ikinci video + görsel/PNG**, kes S, kırp, taşı, keyframe elmasları + denetçide ◆, aralık seç → Kombo, grup) ‖ **G44** yazı izi + kelime kelime altyazı çizimi ‖ **G45** analiz katmanı v1 (`analysis.json`: vuruş/onset, ses tepeleri, sessizlik, LUFS, sahne kesmesi) → **G48** önizlemede dönüşüm tutamakları (ikinci videoyu sürükle/ölçekle/döndür) + kamera kontrolü + maske arayüzü (G43'ten sonra; K-035) ‖ **G51** efekt fabrikası: shader tekniklerinden KENDİ efektlerimiz (K-037) ‖ **G52** shaders.com taşıma, 1. parti ~40 (MIT; ayar/bozma/stil/maske şekli; geçişler G43 sonrası 2. parti) |
| **D — sunum** | **G46** niyet komutları (vuruşa yapıştır, sessizliği kes, altyazı stili, şablon doldur) + MCP doğrulama (kare şeridi, dalga görüntüsü, `checkProject`: saniyede >3 flaş, −14 LUFS) + platform hazır ayarları + güvenli alan ‖ **G47** Kütüphanem (K-032) → demo provası ‖ **G53** geçişler: gl-transitions 168 (MIT/BSD) G33 dönüştürücüsüyle + G43'ün klip arası geçiş modeli |
| **Sonra** | Whisper kelime zamanlı döküm (whisper.cpp + çok dilli model; indirme öğrencinin kararı), yüz/önemli bölge takibi, şablonlar, hız rampası arayüzü, Synth + Fourier şekil/ses (öğrenci: "bakarız, dursun"; K-035), PIN/roller, GPU önizleme, scrub proxy (tüm-kare 480p), LUT/chroma, uygulama içi asistan |

**Ekler:**
- **Anlama katmanı:** içe aktarmada bir kez, çalışma kopyasının yanında `analysis.json` (schemaVersion, ms). Yapay zekâ videoyu bununla "anlar"; niyet komutları buradan okur.
- **Yapay zekâ katmanları:** temel komutlar (var) → niyet komutları (temel komutlardan tek `Batch` = tek geri al) → doğrulama (MCP görüntü araçları + `checkProject`). Uygulama içi asistan ileride aynı komut katmanını kullanır.
- **Mimari kararlar (K-033):** (1) dışa aktarma CPU'da ve kanonik (altın kareler); GPU yalnız önizleme, ölçülürse, sunumdan sonra. (2) netstandard2.0: Dalga B öncesi BM denemesi, sonra karar. (3) DAL soyutlanmaz; kural: SQL Server'a özgü özellik (stored procedure, T-SQL'e özgü sözdizimi) eklenmez → ileride SQLite yolu açık. (4) Işık efektleri (add/screen) lineer uzayda toplanır + yumuşak tavan `c/(1+k·c)`.
- **VFX Factory yöntemleri:** efekt varsayılanları referans videoyla ölçülür (tahminle konanlar denetlenir); her sandbox'ta en az bir bilerek-boz kontrolü; efekt fabrikası (parametrik aile → tohumla çeşit → insan seçer); yeni tuzak aynı gün CLAUDE.md'ye.
- **Açık:** "zamanlayıcı"nın anlamı (geri sayım yazısı mı, efektin her N ms'de/vuruşta tekrarı mı) — öğrenciye sorulacak; v2 şeması ikisine de yer bırakır (yazı öğesi + grup tekrarı).
