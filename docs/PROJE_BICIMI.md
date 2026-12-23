# Proje biçimi (şema 2)

Bir proje tek bir JSON dosyasıdır (`.vfxproj`). **Bu belge şema 2'nin tek tanımıdır**; insanlar, `vfxcli` ve yapay zekâ (MCP) aynı biçimi okur/yazar.
Efekt dosyası (`.sksl`) biçimi ayrı: `EFEKT_YAZMA.md`. Komutların dışarıdan görünüşü: `VFXCLI.md`, `MCP.md`.

Genel kurallar: zaman her yerde **tamsayı ms** ve alan adında birim vardır (`startMs`); konum/boyut **0–1** (tuvale oran); öğelere kalıcı metin
kimliğiyle (`fx_1`, `cl_2`) başvurulur ve **kimlik asla yeniden verilmez** (silinse bile); aynı komut dizisi → bayt bayt aynı JSON.

## 1. Üst düzey alanlar

| Alan | Anlam |
|---|---|
| `schemaVersion` | 2 |
| `fps` | Metin, rasyonel: `"30/1"`, `"30000/1001"` (double yok) |
| `canvas` | `{ width, height, background }` — çıktı boyutu (piksel, çift sayı önerilir) ve `"#RRGGBB"` arka plan |
| `media` | Medya havuzu (dizi). Klipler ona kimlikle (`md_1`) başvurur |
| `camera` | Tüm tuvale uygulanan dönüşüm |
| `tracks` | İzler, **alttan üste çizim sırasıyla** |
| `groups` | Kombo ve vuruş grupları (kimlik listesi; vuruş grubunda ayrıca `recipe`, bkz. "G95") |
| `markers` | `{ id, atMs, label }` |
| `idCounters` | Önek → verilmiş en son numara (`fx mk md cl tx gr trk`). Elle düzenlenmiş dosyada geride kalmışsa açılışta yükseltilir |

### Kanonik örnek
```json
{ "schemaVersion": 2, "fps": "30/1",
  "canvas": { "width": 1080, "height": 1920, "background": "#000000" },
  "media": [
    { "id": "md_1", "kind": "video", "path": "C:\\cache\\kopya.mp4", "sourcePath": "C:\\videolar\\orijinal.mp4", "durationMs": 16946, "width": 478, "height": 850, "hasAudio": true },
    { "id": "md_2", "kind": "audio", "path": "C:\\muzik.m4a", "durationMs": 30000 },
    { "id": "md_3", "kind": "image", "path": "C:\\sticker.png", "width": 512, "height": 512 } ],
  "camera": { "x": 0.5, "y": 0.5, "zoom": 1, "rotationDeg": 0, "shake": { "amp": 0, "freq": 8, "seed": 1 } },
  "tracks": [
    { "id": "trk_v1", "kind": "video", "items": [
      { "id": "cl_1", "media": "md_1", "startMs": 0, "inMs": 1200, "outMs": 6400, "speed": 1,
        "transform": { "x": 0.5, "y": 0.5, "scale": 1, "rotationDeg": 0, "flipH": false, "flipV": false, "opacity": 1, "crop": { "l": 0, "t": 0, "r": 0, "b": 0 } },
        "volume": 1, "fadeInMs": 0, "fadeOutMs": 0, "effects": [], "mask": null } ] },
    { "id": "trk_1", "kind": "effects", "items": [ /* EffectItem'lar, bkz. §4 */ ] },
    { "id": "trk_a1", "kind": "audio", "volume": 0.8, "items": [   /* volume/muted/solo yalnız varsayılandan farklıysa yazılır, bkz. §3 */
      { "id": "cl_2", "media": "md_2", "startMs": 0, "inMs": 0, "outMs": 30000, "speed": 1, "volume": 0.6, "fadeInMs": 0, "fadeOutMs": 500 } ] },
    { "id": "trk_t1", "kind": "text", "items": [
      { "id": "tx_1", "text": "Merhaba", "startMs": 0, "durationMs": 2000,
        "transform": { "x": 0.5, "y": 0.85, "scale": 1, "rotationDeg": 0, "opacity": 1 }, "style": {} } ] } ],
  "groups": [ { "id": "gr_1", "label": "Vuruş kombosu", "items": ["fx_3", "fx_4"], "sourcePackId": 7 } ],
  "markers": [],
  "idCounters": { "fx": 5, "mk": 0, "md": 3, "cl": 2, "tx": 1, "gr": 1, "trk": 4 } }
```

## 2. İz sırası (çok önemli)

`tracks` listesi **alttan üste çizim sırasıdır** (indeks 0 en altta). Bir **effects izi, listede kendinden ÖNCE gelen her şeye uygulanır** (ayar katmanı gibi):
videonun üstüne yazı koyup efekt izini yazının altına alırsanız efekt yazıyı etkilemez. Ses izleri görüntüye girmez. Yeni video izi son video izinin hemen
üstüne konur (effects izleri yeni videoyu da etkilesin); diğer izler en üste.

C# tarafı: JSON'da her iz türü `items` taşır; C#'ta `Track.Items` (effects, `EffectItem`), `Track.Clips` (video/ses, `ClipItem`), `Track.Texts` (yazı) ayrı listelerdir.

## 3. Klip, yazı, tuval, maske, kamera, grup

- **Klip** (`ClipItem`): kaynağın `[inMs, outMs)` aralığı zaman çizgisinde `startMs`'ten başlar. Video, ses ve görüntü aynı sınıf. **Görüntü klibinde `inMs/outMs` yok, `durationMs` var.**
  Ses klibinde `transform`, `effects`, `mask` yok. Aynı izde klipler (ve yazılar) **üst üste binemez**.
  Klip süresi (zaman çizgisinde) = kaynağın `outMs`'ine ulaşma anı; sabit hızda `(outMs − inMs) / speed`.
- **İz ses ayarı** (`volume`, `muted`, `solo`; G42): **yalnız `video` ve `audio` izinde**. `volume` 0–2 çarpan (varsayılan 1; 0,5 = −6 dB, 2 = +6 dB; keyframe YOK), `muted` (iz susar), `solo` (bir iz solo ise solo olmayanlar susar; sessiz + solo aynı izdeyse sessiz kazanır).
  **Yalnız varsayılandan farklıysa yazılır** (eski belge aç-kaydet bayt bayt aynı). Başka izde verilirse belge açılmaz (hata + geçerli türler). Komut: `setTrack`.
- **İz kilidi ve gizleme** (`locked`, `hidden`; G43-c; bool, **yalnız true iken JSON'a yazılır**). `locked` her iz türünde: kilitli izdeki öğeyi (klip, yazı, efekt, klip içi efekt) DEĞİŞTİREN her komut (`moveClip`, `trimClip`, `splitAt`, `removeItem`, `setClip`, `setTransform`, `setMask`, keyframe komutları, `setText`, `setItem`, `addClip/addText/addEffect` ile o ize ekleme…) `TRACK_LOCKED` hatası verir (ipucunda kilidi açan komut; Batch'te hepsi geri döner); okuma, seçim, `setTrack`, `moveTrack`, `removeTrack`, işaret komutları serbest. `hidden` yalnız görüntü izlerinde (video, yazı, efekt; ses izinde hata): gizli iz önizlemede ve dışa aktarmada ÇİZİLMEZ, sesi etkilenmez.
- **`effects` (klip içinde)**: yalnız o klibe uygulanan efektler; aynı `EffectItem` biçimi, `fx` sayacını paylaşır; `startMs`'leri **klibin başına göredir** (klip taşınınca efektler de gider).
- **`transform`**: `x,y` merkezin tuvaldeki yeri (0–1), `scale` 1 = tuvale sığacak boy, `rotationDeg` saat yönü, `opacity` 0–1, `crop` kenarlardan kesilen oran (`l+r < 1`, `t+b < 1`). `anchorX/anchorY` (G101; 0–1, klibin kendi içinde, varsayılan 0,5 ve **yalnız farklıysa yazılır**, keyframe YOK) odak noktasıdır: ölçek ve dönme onun çevresinde olur (ör. zoom'da yüz yerinde kalır).
  Odak, klip `scale 1` ve dönmesizken tuvalde nerede duruyorsa orada kalır; `x,y` yine bütün klibi taşır. En-boy oranı tuvalden farklı bir görseli `fitClip` ile doldurup odağı kaydırırsan görsel de kayar: kenarda boşluk kalırsa `x,y` ile düzelt (`fitClip` odağı ortaya alır).
  Yazıda `flipH/flipV/crop/anchor` yok.
- **Yazı** (`TextItem`, G44): `text` düz metin (`{…}` yer tutucuları olduğu gibi saklanır); stil şeması, kelime kelime altyazı ve hazır stiller aşağıdaki "Yazı (G44)" bölümünde.
- **Maske** (efekt öğesinde ya da klipte): `{ "shape": "rect|ellipse", "x", "y", "w", "h", "feather", "invert" }`, hepsi 0–1 (`feather` 0–0,5). `invert: true` = bölgenin dışına uygula.
  Bilinmeyen şekil (`path`, `fourier` henüz yok) → hata + geçerli şekiller.
- **Kamera**: `x,y` bakılan nokta, `zoom` 1 = olduğu gibi (0,1–20), `rotationDeg`, `shake { amp (tuvalin kısa kenarına oran), freq (Hz), seed }`.
- **Hareket bulanıklığı** (`motionBlur`, G101; 0–1, isteğe bağlı): klipte, yazıda ve kamerada; `canvas.motionBlur` bütün projenin varsayılanı. Öğede yazılı değer varsayılanı ezer (`0` = bu öğede kapalı); hiçbiri yoksa kapalıdır.
  **Yalnız verildiyse yazılır** (eski proje bayt bayt aynı). Komut: `setMotionBlur`. Nasıl çizildiği: "8. Çizim".
- **Grup**: kombo bırakıldığında öğeleri birlikte tutar; **yalnız kimlik listesidir**, öğeler yerinde durur. Bir öğe en fazla bir grupta. `placePack` yerleştirdiği öğeleri `sourcePackId` ile grup yapar. Vuruşlara konan grup isteğe bağlı `recipe` taşır ("G95").
  Klip bölününce sağ parça aynı gruba girer.

### Yazı (G44)

`TextItem { id, text, startMs, durationMs, transform, style, words? }`. `transform.x/y` metin bloğunun MERKEZİ (0–1); `scale`, `rotationDeg`, `opacity` blokla birlikte (keyframe'lenebilir).
Yazı izi iz sırasındaki yerinde çizilir: altındaki her şeyin üstüne; **üstündeki** effects izi yazıyı da etkiler, altındaki etkilemez (§2).

**`style`** — yalnız varsayılandan farklı alanlar yazılır; eski boş `{}` aynen kalır. Hepsi denetlenir (bilinmeyen alan, tür, aralık, yazı tipi/eğri adı → belge açılmaz ya da komut reddedilir; hata + geçerli değerler + "bunu mu demek istediniz").
Piksel değerleri **1080p referanslıdır** (tuval yüksekliğine ölçeklenir).

| Alan | Anlam | Varsayılan / aralık |
|---|---|---|
| `font` | `Inter`, `NotoSans`, `Anton`, `BebasNeue` (projeyle gelen OFL yazı tipleri; sistem yazı tipi YOK) | `Inter` |
| `weight` | `regular` / `bold` (Anton ve BebasNeue tek kalınlık: normal dosya kullanılır) | `bold` |
| `sizePx` | yazı yüksekliği | 64 (4..1000) |
| `color` | `#RRGGBB` | `#FFFFFF` |
| `stroke` | `{ color, widthPx }` kontur, yazının DIŞINA (dolgu üstte) | yok; color `#000000`, widthPx 4 (0..100) |
| `shadow` | `{ color, opacity, blurPx, dxPx, dyPx }` | yok; `#000000`, 0,6 (0..1), 8 (0..200), 0, 4 (−300..300) |
| `box` | `{ color, opacity, paddingPx, radiusPx, perLine }` arka kutu; `perLine: true` her satıra ayrı (üst üste binenler tek şekil), `false` tüm bloğa tek kutu | yok; `#000000`, 0,7, 12 (0..200), 8 (0..200), true |
| `align` | `left` / `center` / `right` | `center` |
| `maxWidth` | tuval genişliğine oran; aşınca kelime sınırından satır kayar | 0,9 (0,05..1) |
| `lineHeight` | satır aralığı çarpanı (× sizePx) | 1,15 (0,5..3) |
| `letterSpacingPx` | harf aralığı | 0 (−20..200) |
| `case` | `none` / `upper` / `lower` — **Türkçe kurala göre** (`i→İ`, `ı→I`; kimlik değil, kullanıcı METNİ olduğu için sabit tr-TR) | `none` |
| `in` / `out` | `{ kind, ms, curve }`; kind: `fade`, `pop` (ölçek 0,6→1), `slideUp`, `slideDown`, `typewriter` (harf harf), yalnız `in`'de `wordPop` (kelime kendi `startMs`'inde pop yapar; `words` yoksa `pop` gibi); `ms` 0..10000 (varsayılan 300; typewriter 600, wordPop 150); `curve` = eğri adı (`listCurves`; `in` için varsayılan `outBack`/`outCubic`/`linear`) | yok |
| `highlight` | etkin kelime: `{ color, scale, box }` (`scale` 0,5..3; kelime kendi merkezinde büyür, satır kaymaz) | yok |
| `upcomingOpacity` | henüz konuşulmamış kelimelerin opaklığı (karaoke) | 1 (0..1) |

**`words`** (isteğe bağlı, kelime kelime altyazı): `[{ "text": "Merhaba", "startMs": 0, "durationMs": 400 }, …]` — zamanlar ÖĞENİN BAŞINA göre, **artan, örtüşmeyen** ve öğe süresi içinde
(bozuk liste → belge açılmaz, hangi kelime olduğu söylenir). Varsa ekranda `text` yerine kelimeler dizilir (aynı satır kaydırma kuralı). Etkin kelime = `startMs ≤ t < startMs + durationMs`;
vurgu kelimenin `startMs` karesinde başlar (0 kare gecikme). `words` yalnız varsa yazılır. Yazının metni `setText` ile değişirse kelime listesi silinir (uyarı verir). Tek kelimeyi düzeltmek için `setWord text`: ana metindeki o kelime de düzelir, zamanlar ve satır sonları kalır (G109).

**Hazır stiller** (`applyTextStyle`; liste: `listTextStyles` / `vfxcli text-styles` / MCP `list_text_styles`): **Altyazı** (Inter kalın 54, beyaz, siyah kontur 4), **Başlık** (Anton 120, büyük harf, gölge, belirir/söner),
**Kelime vurgusu** (Inter kalın 72, etkin kelime #FFD400 ve ×1,15, gelecek kelimeler %50, wordPop), **Kutulu** (Noto kalın 48, %70 siyah kutu, köşe 12), **Neon** (Bebas 110, #7DF9FF + aynı renkte bulanık gölge), **Alt bant** (sol hizalı Inter 44, yarı saydam tek kutu, aşağıdan kayar).

## 4. Animatable (keyframe)

Sayı olan her alan iki biçimden biri olabilir:
```json
"x": 0.5
"x": { "keys": [ { "tMs": 0, "v": 0.2 }, { "tMs": 500, "v": 0.8, "ease": "smooth" } ] }
```
- `tMs` öğenin **kendi başlangıcına göre** (klip/efekt/yazı için `startMs`'ten itibaren; klip içindeki efektte efektin kendi başı; **kamerada proje başından**).
- Anahtarlar `tMs`'e göre artan sırada, aynı `tMs` iki kez olmaz, `tMs ≥ 0`. Bozuk liste → belge açılmaz (anlaşılır hata).
- `ease` = **o anahtardan SONRAKİ parçanın** eğrisi (varsayılan `linear`). İlk anahtardan önce ilk değer, son anahtardan sonra son değer.
- **Taban değer = ilk anahtarın değeri.** C# özellikleri (`Intensity`, `Transform.X`…) tip değiştirmez; anahtarlar öğenin `Animations` sözlüğünde (`"params.amplitude"` → liste).
  Anahtarlı alan doğrudan `setTransform`/`setClip` ile değiştirilemez (hata, çözüm: `setKeyframe` ya da `clearKeyframes`).

Keyframe'lenebilen yollar: `intensity`, `mix`, `params.<sayı parametresi>` (renk değil); `transform.x|y|scale|rotationDeg|opacity`, `transform.crop.l|t|r|b`; `volume`;
`speed` (video/ses); `mask.x|y|w|h|feather` (maske varsa); kamerada `x|y|zoom|rotationDeg|shake.amp|shake.freq` (id `camera`).

### Eğriler (arada ilerleme `0 → 1`; değer = v₀ + (v₁ − v₀) · ilerleme)
`ease` artık TEK eğri kütüphanesinden (`MyProject.Effects\Easing`, zarfla ortak) gelir: 5 klasik ad + 30 Penner eğrisi + özel `cubic-bezier(x1, y1, x2, y2)`.
Tam ad listesi ve gözle açıklamalar: **`docs\EFEKT_YAZMA.md` "Zarf eğrileri"** tablosu; makinece: `CommandRegistry.ListCurves()` (sorgu `listCurves`) →
`[{ "name", "family", "kind": "in|out|inOut|classic|custom", "description" }]` (LLM/MCP eğri adlarını buradan öğrenir).

| ease | Gözle ne yapar |
|---|---|
| `linear` | Sabit hızla kayar |
| `smooth` | Yumuşak kalkış, ortada hızlanır, yumuşak iniş; orta noktada tam 0,5 |
| `exp` | Hızlı başlar, hedefe yaklaştıkça yavaşlar |
| `bounce` | Hedefe varır, iki kez geri seker (Penner `outBounce`'tan farklı) |
| `step` | Parça boyunca eski değerde durur, sonraki anahtarda birden atlar |
| `inQuad` … `inOutBounce` | 30 Penner eğrisi (ad büyük/küçük harf duyarlı: `outBack`, `inOutCubic`) |
| `cubic-bezier(0.25, 0.1, 0.25, 1)` | CSS ile aynı yazım; x1, x2 ∈ [0,1], y1, y2 ∈ [−1,2] |

- Yanlış ad → `INVALID_VALUE` + "bunu mu demek istediniz: 'outQuad'?" (`setKeyframe` ve belge okuyucu).
- **Aşma serbest:** `outBack`, `outElastic`, `y > 1` Bezier hedefi aşıp döner; keyframe değeri KIRPILMAZ (`transform.x` hedefi geçip dönebilir).
  **Tek istisna `speed`:** hız integrali "hız ≥ 0,1" varsayar; şerit toplamında hız `Animatable.MinSpeed` (0,1) altına inmez (aşmalı eğri bunu bozmasın).
- Eski belgeler değişmeden açılır; eski beş ad bit bit aynı sonucu verir.

### Zarf (`envelope`) — yükseliş + tutma + sönüm
```json
"envelope": { "attackMs": 40, "holdMs": 120, "decayMs": 300, "curve": "exp",
              "attackCurve": "outQuad", "holdEndLevel": 1, "holdCurve": "linear",
              "holdPulse": { "hz": 6, "depth": 0.4, "shape": "sine" } }
```
- `curve` = SÖNÜM eğrisi (eski ad, anlamı değişmedi). `attackCurve` = YÜKSELİŞ eğrisi (yoksa `outQuad`). `holdPulse` = tutmada nabız (yoksa düz tutma).
- `holdEndLevel` (0–1,25, yoksa 1) = tutmanın SONUNDAKİ güç; `holdCurve` (yoksa `linear`) = tutmada gücün 1'den bu seviyeye gidiş eğrisi. `holdEndLevel = 1` iken tutma düz tepedir ve eski sonuçla bit bit aynıdır; nabız bu tabanın üstüne biner, sönüm tutmanın son seviyesinden başlar.
- Üçü de aynı biçimde: efekt üst bilgisi, preset, proje öğesi. **Yeni alanlar yalnız varsayılandan farklıysa yazılır**: eski belge aç-kaydet bayt bayt aynı kalır.
- `uEnv` en çok **1,25**'e kırpılır (aşmalı eğri vuruşta %25 "fazla" yapabilir). Ayrıntı: `docs\EFEKT_YAZMA.md`.
- Komutlar: `addEffect` / `setItem` `envelope` şemasında `attackCurve`, `holdEndLevel`, `holdCurve`, `holdPulse` (`depth: 0` nabzı kaldırır); `setKeyframe.ease` metindir (şemada liste + cubic-bezier örneği).

### Zarfla birlikte
Zarf (`envelope` → `uEnv`) efektin **genel güç eğrisidir**, keyframe tek bir parametrenin eğrisi. Render ikisini **çarpar**: etkin değer = keyframe değeri × zarf.

### Hız integrali
Hız eğrisinin **altındaki alan, kaynakta kat edilen süredir**: hız 2 iken zaman çizgisinde 1000 ms geçince kaynakta 2000 ms ilerlenir (alan = 2 × 1000).
Kaynak zamanı: `inMs + ∫₀^(t − startMs) speed(τ) dτ`. Doğrusal ve `step` parçalarda alan kesin (yamuk / dikdörtgen); `smooth/exp/bounce` parçalarda 1 ms'lik şeritlerin toplamı (belirlenimli).
Hız aralığı **0,1–10** (geri sarma yok). Klip, kaynak `outMs`'e ulaştığı anda biter: hız 1→3 doğrusal 1000 ms ise ilk 1000 ms'de (1+3)/2·1000 = 2000 ms kaynak tüketilir.

## 5. Sorgular (`Timeline`, saf fonksiyonlar)
`ActiveAt(doc, ms)` (etkin klipler iz sırasıyla + yerel/kaynak zamanları, etkin efektler, yazılar; ms düzeyinde sorgudur, çizim aşağıdaki kare ızgarasını kullanır) · `SourceMs(clip, ms)` · `ClipEndMs(clip)` · `ProjectDurationMs(doc)`.
Kare ↔ ms çevirisi yalnız `TimeMap` ile.

### Tamsayı ms, kare ızgarası (G100: `FrameGrid`)
Belgede zaman tamsayı ms'dir; 30 fps'te kareler 0; 33,33; 66,67; 100… ms'dedir. Çizim her öğeyi **en yakın kareye oturtur**; belgedeki ms değişmez.
- Efekt, klip efekti, klip ve yazının **başı ve sonu** en yakın kareye oturur (yarım karede yukarı). Aynı ms'yi paylaşan uç uca iki öğe aynı kareye oturur: arada boş ya da çift kare olmaz.
- Süresi 0'dan büyük efekt **en az bir karede** görünür. "2. karede tek kare" 30 fps'te `startMs` 67 (66 da olur), süre 33. Yarım kareden kısa kalan klip/yazı karesini uzun komşusundan alır; komşunun da tek karesi varsa görünmez.
- **Yerel zaman** (zarf, keyframe, kaynak) oturan başlangıçtan sayılır: ilk karede tam 0. Zarfın tepesi ilk karede kaybolmaz.
- **Keyframe** ve modülatörün **vuruş** anları da en yakın kareye oturur (`"step"` anahtarı bir kare geç kalmaz). Hız ve ses düzeyi anahtarları oturtulmaz; ses örnek hassasiyetindedir.
- **Geçiş** penceresi, kesme anının oturduğu kadar kayar: ortası kliplerin değiştiği karede kalır.
- `frame`, `contact-sheet`, önizleme ve dışa aktarma aynı kareyi verir. Son yarım karedeki bir an, projenin son karesini gösterir.

## 6. v1 → v2 yükseltme (otomatik)
v1 dosyaları açılırken `ProjectMigrations.Steps[1]` çalışır:
- tek `media` nesnesi → `media: [ md_1 ]` (`kind: video`; `hasAudio` bilinmediği için yazılmaz);
- listenin BAŞINA `trk_v1` video izi ve `cl_1` (`md_1`, `startMs 0`, `inMs 0`, `outMs = durationMs`, `speed 1`) eklenir; effects izleri aynen ardından gelir;
- `canvas` = medya boyutu (yoksa 1920×1080, `#000000`), `camera` varsayılan, `groups` boş, `idCounters`'a `md cl tx gr trk` eklenir;
- medyasız v1 → boş `media`, video izi yok.
Yükseltilmiş belge yeniden kaydedilip açılınca bayt bayt aynıdır. `schemaVersion` bizimkinden büyükse açılmaz (SCHEMA_VERSION hatası).
Eski koda uyumluluk: `doc.Media` = ilk video medyası, `doc.EffectsTrack` = ilk effects izi.

## 7. Komutlar
Hepsi geri al/yinele ile çalışır, `Batch` içinde atomiktir. Hata biçimi `{code, message, hint, path}`; hint'te geçerli değerler / "en yakın boş yer" / "bunu mu demek istediniz".
Güncel liste ve şema: `vfxcli commands`. Yeni komutlar:

| Komut | Örnek |
|---|---|
| `addMedia` | `{"path":"C:\\v\\a.mp4","durationMs":10000,"width":1920,"height":1080}` → `md_N` |
| `removeMedia` | `{"id":"md_2"}` — hiçbir klipte kullanılmayan medyayı havuzdan çıkarır, dosyaya dokunmaz; kullanılıyorsa hangi kliplerde olduğunu söyleyip reddeder (G106) |
| `addClip` | `{"media":"md_1","startMs":0,"inMs":1000,"outMs":9000}` (`track` yoksa yeni iz) → `cl_N` |
| `moveClip` | `{"id":"cl_2","startMs":5000}` (binerse OVERLAP + en yakın boş yer) |
| `trimClip` | `{"id":"cl_2","outMs":6000}` · baş kırpmada `{"id":"cl_2","inMs":1000,"keepContentAnimation":true}` (G43-b): klibin keyframe'leri ve klip içi efektleri kaynak içeriğe göre yerinde kalır (yerel zamanları Δkaynak/hız kadar −kayar; 0'ın soluna düşenler `splitAt` kuralıyla sınırda tek anahtara iner, tümüyle kırpılan klip efekti silinir, sınırı aşanın kalan kısmı 0'dan başlar; sola uzatmada +kayar). Varsayılan `false` = eski davranış (anahtarlar dokunulmaz). Hızı anahtarlı klipte hata. `startMs`'i çağıran ayrıca `moveClip` ile kaydırır |
| `splitAt` | `{"id":"cl_1","atMs":3000}` · yazıda `{"id":"tx_1","atMs":1500}` (G106) — sol eski kimlik, sağ yeni kimlik |
| `replaceClipMedia` | `{"id":"cl_1","media":"md_3"}` · aynı videonun başka kopyasıysa `"keepRange":true` — klibin dosyasını yerinde değiştirir; kurallar: "G106" |
| `removeItem` | `{"id":"cl_2"}` (efekt, klip, yazı, grup) |
| `setClip` | `{"id":"cl_1","speed":2,"volume":0.6,"fadeInMs":200}` |
| `setTransform` | `{"id":"cl_1","scale":0.5,"opacity":0.8,"crop":{"l":0.1}}` · odak: `{"id":"cl_1","anchorX":0.5,"anchorY":0.3}` (G101) |
| `setCanvas` | `{"aspect":"9:16"}` (1080×1920; `16:9`, `1:1` 1080×1080, `4:5` 1080×1350) ya da `{"width":1080,"height":1920,"background":"#112233"}` (çift sayı) |
| `setCamera` | `{"zoom":1.5,"shake":{"amp":0.02,"freq":10,"seed":3}}` |
| `setMotionBlur` | `{"amount":0.5}` (bütün proje) · `{"id":"cl_1","amount":0.8}` (klip, yazı ya da `camera`; varsayılanı ezer) · `{"id":"cl_1","inherit":true}` (kendi değerini sil) (G101) |
| `setMask` | `{"id":"fx_1","mask":{"shape":"ellipse","x":0.5,"y":0.5,"w":0.4,"h":0.4,"feather":0.1}}` ya da `"mask":null` |
| `setKeyframe` | `{"id":"fx_1","path":"params.amplitude","tMs":300,"v":60,"ease":"exp"}` (geçersiz yol → UNKNOWN_PATH + geçerli yollar) |
| `setKeyframes` | `{"id":"cl_1","keys":[{"path":"transform.scale","tMs":0,"v":1.4,"ease":"outExpo"},{"path":"transform.scale","tMs":300,"v":1}]}` — tek komutta birçok anahtar (alanlar farklı olabilir); hepsi ya da hiçbiri, tek geri al (G101) |
| `removeKeyframe` / `clearKeyframes` | `{"id":"fx_1","path":"params.amplitude","tMs":300}` / `{"id":"fx_1","path":"params.amplitude"}` |
| `addText` / `setText` | `{"text":"Merhaba","startMs":0,"durationMs":2000}` / `{"id":"tx_1","text":"Selam"}` |
| `setTextStyle` | `{"id":"tx_1","style":{"color":"#FFD400","stroke":{"widthPx":6}}}` — stili BİRLEŞTİRİR (iç içe nesneler alan alan; değer `null` = alan varsayılana döner); doğrulanır; kaydırıcı sürüklemesi tek geri al adımı (G44) |
| `applyTextStyle` | `{"id":"tx_1","style":"Altyazı"}` — hazır stil, öğenin stilini TÜMÜYLE değiştirir (yanlış ad → NOT_FOUND + öneri) (G44) |
| `splitWords` | `{"id":"tx_1","mode":"even"}` — metni kelimelere böler, süreyi kesintisiz dağıtır (`even` eşit, `chars` harf sayısıyla orantılı; toplam süre korunur) (G44) |
| `setWord` | `{"id":"tx_1","index":2,"startMs":900,"durationMs":300,"text":"güzel"}` — kelime zamanı/yazısı (öğenin başına göre; örtüşme/taşma reddedilir). `text` öğenin ana metnini de düzeltir; içindeki boşluk bölünmez boşluk olur; ana metin kelime listesiyle örtüşmüyorsa yalnız kelime değişir (G44, G109) |
| `importSrt` | `{"path":"C:\\a.srt","track":"trk_t1","style":{"sizePx":48},"words":"even"}` — her altyazı bir yazı öğesi, tek geri al adımı; UTF-8 (BOM'lu/BOM'suz), `00:00:01,500` (virgül/nokta), bozuk satırda satır numarası; örtüşenin bitişi kısaltılır; `track` yoksa yeni yazı izi (G44) |
| `groupItems` / `ungroup` | `{"ids":["fx_1","tx_1"],"label":"kombo"}` / `{"id":"gr_1"}` |
| `addTrack` / `moveTrack` | `{"kind":"audio"}` / `{"id":"trk_a3","index":0}` (0 = en alt). `addTrack` da isteğe bağlı `index` alır (0..iz sayısı); verilmezse video son video izinin üstüne, ötekiler en üste (G94) |
| `moveToLayer` | `{"ids":["fx_1"],"direction":"up"}` · `{"ids":["cl_2"],"track":"trk_v3","deltaMs":500}` · `{"ids":["gr_1"],"newTrackAt":2}` — öğeyi başka katmana taşır; kurallar: "G94: katmanlar" |
| `setTrack` | `{"id":"trk_a1","volume":0.6,"muted":false,"solo":true}` — iz ses ayarı (yalnız video/ses izi; verilmeyen alan değişmez; `volume` sürüklemesi tek geri al adımı). G43-c: `{"id":"trk_v1","locked":true,"hidden":true}` — kilit (her tür) ve gizleme (ses izi hariç) |
| `removeTrack` | `{"id":"trk_a2"}` — YALNIZ boş iz silinir (doluysa hata + "önce removeItem"); belgedeki son efekt izi silinmez (G43) |
| `moveKeyframe` | `{"id":"cl_2","fromMs":600,"toMs":800}` — anahtarı zamanda taşır, değer ve eğri korunur; `path` verilmezse o andaki BÜTÜN yollar (zaman çizgisindeki elmas); hedefte aynı yolda anahtar varsa hata; kamerada proje başından (G43) |

### `splitAt` kuralı
Klip `atMs`'te ikiye bölünür (kesim zaman çizgisi anıdır; kaynakta kesim = `SourceMs(atMs)`, en yakın ms). Sol parça eski kimliği, sağ parça yeni `cl_N` kimliğini alır.
- **Keyframe'ler** kesimde ikiye ayrılır: her iki parça kesim anında AYNI değeri gösterir (sol: kesimden öncekiler + kesim anındaki değer; sağ: 0'da kesim değeri + sonrakiler, `atMs` kadar sola kaydırılmış).
- **Klip efektleri**: tümüyle solda kalan solda, tümüyle sağda kalan sağda (başlangıcı kaydırılır, kimliği korunur); kesimi aşan efekt İKİ parçaya konur (sağdaki yeni `fx_N`, zarf kalan süreye göre).
- Sol parçanın `fadeOutMs`'i sağa geçer, sağın `fadeInMs`'i 0 olur; maske, dönüşüm, ses düzeyi kopyalanır; klip bir gruptaysa sağ parça da gruba girer.
- Toplam süre korunur.
- **Yazı (G106):** sağ parça yeni `tx_N` alır; stil, karışım, dönüşüm, hareket bulanıklığı ve modülatörler iki parçada da vardır, keyframe ve grup kuralı kliptekiyle aynıdır.
  - Kesim anında yazı sönüp yeniden belirmesin diye stilin `out` alanı yalnız sağda, `in` alanı yalnız solda kalır. İstisna: `wordPop` girişi, sağda kelime varsa orada da kalır.
  - `words`: kelime başladığı parçaya gider; kesime denk gelen kelime solda kalır ve kesimde biter. İki parçada da kelime varsa her parçanın `text`'i kendi kelimeleridir; birine hiç kelime düşmezse o parça bütün metni kelime zamansız gösterir.

## 8. Çizim (render)
Önizleme, dışa aktarma ve tek kare PNG **aynı** `Compositor`'ı kullanır (`MyProject.Engine\Render`). Boyut = `canvas` (önizlemede 480p'ye ölçekli; oranlar korunur, `@unit px` değerleri tuval yüksekliğine göre).

**Katman sırası** (bir kare, ms anında):
1. Tuval `canvas.background` ile doldurulur.
2. `tracks` **alttan üste** gezilir: video izi → o an etkin klip: kaynak kare (hız dahil `SourceMs`) → klibin kendi `effects`'i → `crop` → `transform` → `opacity` ile SrcOver; `mask` varsa alfa × maske.
   Görüntü klibi bir kez çözülür (premultiplied alfa; kenarda hale yok). Effects izi → o ana kadar oluşan tuvale efekt zinciri (ayar katmanı); öğenin maskesi varsa sonuç = `mix(girdi, efektli, maske)`. Ses izleri atlanır. Yazı izi (G44) → o an etkin yazılar `TextRenderer` ile çizilir (aşağıda "Yazı çizimi").
3. **Kamera** en son, tüm tuvale.
Keyframe'li her sayı öğenin yerel zamanında okunur; efekt parametresi = keyframe değeri, zarf (`uEnv`) yine çarpandır.

**Dönüşüm:** `M = T(x·W, y·H) · R(rotationDeg, saat yönü) · S(flip) · S(scale · sığdır) · T(−klip merkezi)`. Önce klibin merkezi orijine alınır, ölçeklenir (`scale 1` = tuvale sığacak boy), aynalanır, döner, sonra merkezi (x, y)'ye taşınır. `crop` klibin kutusundan kenar keser (kalan pikseller yerinde kalır).

**Maske:** kapsama = `1 − smoothstep(−f, +f, sd)`; `sd` işaretli uzaklık (negatif = içeri), `f = max(feather, 1 piksel)`; `invert` → `1 − kapsama`. Efekt maskesi tuvale, klip maskesi klibin kendi kutusuna (klibin dönüşümüyle birlikte) göredir; `w,h` kutu genişliği/yüksekliğine oran.

**Kamera:** `x,y` bakılan nokta ekranın ortasına gelir; `zoom` ve `rotationDeg` (sahne saat yönünde döner) o nokta etrafındadır. Sarsıntı: kare zamanından tohumlu yumuşak gürültü (`System.Random` yok); kenarlar görünmesin diye `1 + 2·amp` kadar yakınlaşılır. Kameranın dışında kalan yer arka plan rengidir.

**Hareket bulanıklığı (G101):** deklanşör karenin anını ortalar ve `motionBlur` × kare süresi kadar açık kalır (1 = 360°). `x`, `y`, `scale`, `rotationDeg` (kamerada `x`, `y`, `zoom`, `rotationDeg`, sarsıntı) keyframe ya da modülatörle bu sürede değişiyorsa öğe yolu boyunca 4–16 yerden okunur ve **lineer ışıkta** ortalanır.
- Örnek sayısı yolun uzunluğundan gelir; 1 pikselden kısa yolda (ve hareket yokken) olağan çizim kullanılır: aynı baytlar, ek maliyet yok.
- Her piksel örneklerini kendi payı kadar kaydırır (pay piksel yeri + öğe kimliği + kareden): ayrı kopyalar yerine kesintisiz iz görünür, sonuç belirlenimlidir.
- Yalnız dönüşüm yeniden örneklenir: klip efektleri karede bir kez çalışır. Opaklık, kırpma ve maske karenin anındaki değerdir. Efekt izindeki efektler (`zoompunch`, `shake`…) ve yazının giriş/çıkış canlandırması iz bırakmaz.
- **Sıçrama hareket değildir:** `"step"` anahtarı, vuruş anı, kare/testere dalganın atlaması ve klibin başı izi keser; iki yer birden görünmez.
- Önizleme, dışa aktarma ve `frame` aynı örnek sayısını kullanır.

**Işık efektleri (blend add/screen) lineer uzayda karışır:** kare ve ışık lineere açılır (kodlu², yani sRGB'nin kare yaklaşımı), toplanır/screen yapılır, geri kodlanır (√). 0,5 gri + 0,5 gri ışık ≈ 0,71 (eski gamma toplamı 1,0). normal/multiply değişmedi.

**Hızlı yol:** tek video klibi (0'dan medya sonuna, hız 1, varsayılan dönüşüm, tuval = medya boyutu, kamera varsayılan, keyframe/maske/klip efekti yok, videonun üstünde tek effects izi) eski yolla çizilir (bayt bayt aynı) ve kaynağın sesi kopyalanır.

**Yazı çizimi (G44, `TextRenderer`).** Yerleşim "1080p referans" biriminde yapılır (yazı yüksekliği `sizePx`, tuval genişliği `refW = genişlik × 1080 / yükseklik`), satırlar bu birimde ölçülüp kırılır, çizerken tuvale `k = yükseklik / 1080` ile ölçeklenir:
480p önizleme ile 1080p dışa aktarma **aynı** satır kırılımını verir. Sıra: arka kutu → her kelime için [vurgu kutusu] → gölge (Gauss sigma ≈ `blurPx / 2`) → kontur → dolgu.
Kontur dolgudan ÖNCE çizilir: çizgi (genişlik `2·widthPx`) yazı kenarının iki yanına yayılır, dolgu iç yarısını örter, geriye yalnız DIŞA taşan `widthPx` bant kalır. `opacity < 1` ve giriş/çıkış solması blok katmanı olarak çizilir (kontur dolgunun içinden görünmesin).
Yerleşim (metin, kelimeler, stil, `refW`) anahtarıyla önbelleklenir; kare başına yalnız çizim. Yazı tipleri `FontLibrary` ile gömülü dosyadan bir kez yüklenir. Yazı öğesi yoksa hızlı yol (ve eski çıktı) aynen korunur: yazı öğesi olan belge basit sayılmaz.

### Ses (G42: `AudioMixer`)
Çok klipli projede ses **karıştırıcıdan** gelir (`MyProject.Engine\Audio`): UI ve ffmpeg süreci bilmeyen çekirdek; kaynak `IAudioSource` arkasındadır (gerçeği ffmpeg, testte sentetik sinüs).
Karıştırılan: ses izlerindeki klipler + `hasAudio` ≠ `false` olan video klipleri (`hasAudio` bilinmiyorsa kaynak bir kez ffprobe ile sorar, belgeye YAZILMAZ). Görüntü klibi ve yazı sessizdir.

**Kazanç çarpımı** (her örnek için): `klip volume` (keyframe'li olabilir, klibin yerel zamanında) × `sönme` (fadeIn/fadeOut, eğri `smooth`) × `iz volume` × (iz `muted` ise 0) × (herhangi bir iz `solo` ise ve bu iz solo değilse 0) × ana ses (1).
Kazanç her örnekte değil **1 ms'lik düğümlerde** hesaplanır, aralarında doğrusal geçilir (basamak = cızırtı olmasın). Sönme eğrisi `smooth`: kulak ses düzeyini logaritmik duyar, doğrusal sönme ucu çok hızlı/çabuk bitmiş duyurur; smooth ucunda sakin, ortasında dengelidir.
`volume 0,5` = −6,02 dB (genlik yarı; "yarı yüksek" değil), `volume 2` = +6,02 dB. **Toplama sırası sabittir** (iz sırası, sonra klip sırası): aynı belge = bayt bayt aynı PCM.

**Hız:** kaynak zamanı `Timeline.SourceMs` ile aynıdır (hız integrali). Sabit hız ≠ 1 → ffmpeg `atempo` (perde korunur; 0,5–2 dışı zincirlenir: 4× = `atempo=2,atempo=2`). **Keyframe'li hız → o klibin sesi susar** ve `AUDIO_SPEED_KEYFRAMED` uyarısı verilir ("Hızı değişen (keyframe'li) klipte ses henüz çalınmıyor; sabit hız verin ya da sesi ayrı ses klibi olarak ekleyin."); görüntü bozulmaz.

**Sınırlayıcı** (ana çıkış, sert kırpma YOK): önce kazanç azaltma (tepe 0,89 = −1 dBFS'yi aşarsa ses tümüyle o oranda kısılır; 0,3 ms'de iner, 100 ms'de açılır; dalganın şekli korunur), sonra yumuşak tavan `|x| ≤ 0,89 → aynen`, üstü `0,89 + 0,109·tanh((|x|−0,89)/0,109)` (çıkış ≤ 0,999). Dizinin altındaki ses hiç kısılmamışsa bit bit aynen geçer. Sert kırpma dalgayı kare dalgaya yaklaştırır; tek harmonikler "çatırtı" diye duyulur.

**Dışa aktarma:** basit proje (tek video klibi, iz/klip ses ayarı varsayılan) kaynağın sesini bayt bayt kopyalar (eski yol). Aksi halde karıştırıcı sesi `%TEMP%fx_mix_*.wav.part` → doğrulama → `.wav` (48 kHz s16 stereo) olarak yazar, `FrameWriter` bunu aac 192k ekler, WAV silinir (iptalde de). Ses süresi `Timeline.ProjectDurationMs` (en az video süresi; kısa ses sessizlikle doldurulur: `-shortest` görüntüyü kesmesin).
Basit projede iz/klip ses ayarı (düzey, sessiz, solo, sönme) varsayılandan farklıysa kopya o ayarları yok sayardı: karıştırıcı devreye girer.
**Uyarılar** (`ExportResult.Warnings`, ExportDialog'da gösterilir): `AUDIO_SPEED_KEYFRAMED`; kesik/bozuk ya da açılamayan kaynak → `MEDIA_DECODE_WARNING` ("'cl_2' klibinin sesi okunamadı, klip sessiz: …"; o klip susar, karıştırma ve dışa aktarma sürer); `AUDIO_NOT_EXPORTED` yalnız karışmış ses dosyası gerçekten yazılamadıysa (çıktı sessiz kalır).

**Önizleme:** basit projede eski yol (dosyadan). Aksi halde `PreviewAudio` karıştırıcıdan beslenir (aynı waveOut çıkışı ve ses saati); besleyici her 50 ms'lik blokta belgenin son anlık görüntüsünü okur, çıkış kuyruğunu ≤ 100 ms dolu tutar (ses düzeyi değişikliği ≲ 150–200 ms'de duyulur); klipler başlamadan 1 sn önce kaynakları açılır (klip sınırında kesinti olmasın). Atlamada karıştırıcı yeniden başlar (≤ 150 ms).
Ölçümler (`PreviewPlayer.AudioLevels`): iz başına ve ana çıkış tepesi, sınırlama durumu — Ses panelinin göstergeleri bunu okur.

Dışa aktarma süresi `Timeline.ProjectDurationMs`.

### GPU (Skia OpenGL, G54)
- **Arka uç:** `RenderBackend = Cpu | Gpu | Auto`. **Kütüphane varsayılanı Cpu** (sandbox, `vfxcli`, MCP, küçük resim: belirlenimli). GPU'yu yalnız arayüz ister: editör önizlemesi (`Auto`), dışa aktarma (`Auto`; "Tam doğru (CPU)" işaretliyse `Cpu`), `vfxcli render --gpu`.
- **Akış:** kare GPU dokusuna bir kez yüklenir, Compositor + bütün efekt zinciri GPU yüzeylerinde (ping-pong) çizilir, sonuç bir kez `ReadPixels` ile BGRA bayta iner. Görsel (PNG) dokusu bir kez yüklenip önbellekte kalır. Efekt/karışım/Compositor mantığı **tek kopya**dır; CPU ve GPU yalnız hedef türünde (`RenderTarget`: bitmap ya da GPU yüzeyi) ayrılır.
- **Düşüş (hata = CPU):** GL bağlamı kurulamadı, shader GPU'da derlenmedi (ilk kullanımda sentinel sınaması), yüzey/doku oluşmadı, okuma başarısız, bağlam kapandı → o kare CPU'da yeniden çizilir, oturumun geri kalanı CPU'da sürer; neden `%LOCALAPPDATA%\VideoEfektEditoru\logs\render.log`'a (tek satır: tarih | GL_VENDOR | GL_RENDERER | GL_VERSION | arka uç | neden) ve `BackendInfo` metnine ("GPU: Intel(R) UHD …" / "CPU (neden)") yazılır. Çökme ve sessiz siyah kare yoktur.
- **İş parçacığı:** GL bağlamını kuran, kullanan ve bırakan aynı iş parçacığıdır (önizlemede "PreviewRender"); başka iş parçacığından GPU nesnesine erişim `GpuThreadException` verir. UI'ya yalnız bitmiş kare (bayt) gider.
- **Testler ve altın kareler CPU'dadır:** bayt bayt aynılık yalnız CPU'da vardır; GPU, CPU ile kanal başına ≤ 2/255 (yumuşak girdide) aranarak sınanır.
- **Bilinen farklar:** GPU kayan noktası ve örnekleme sınırı CPU'dan az farklıdır; hash/gürültü kullanan efektlerde (`filmgrain`, `vhs`, `digitalnoise`…) sin-hash fark verir (G41'de tamsayı hash ile çözülecek), geometri kenarlarında ayrık piksel kayabilir. Ayrıntı: `g54_gpu_cpu_fark.txt`.
- **Ortam değişkeni `VFX_GPU`:** `off` = `Auto` yine de CPU; `fail` = bağlam bilerek kurulmaz (düşüş testi).
- **Optimus (dizüstü):** varsayılan GL bağlamı tümleşik kartı seçer; programdan NVIDIA zorlanmaz. NVIDIA için: Windows Ayarlar → Grafik → MyProject.UI.exe → Yüksek performans.

## G57-B: karışım modu, hazır animasyon, Sığdır/Doldur, tuvalde tut-sürükle

- **`blend`** (klip, yazı, efekt öğesi): `normal · screen · add · multiply · overlay · softlight · darken · lighten`. Klipte/yazıda "normal" belgeye YAZILMAZ (eski projeler bayt bayt aynı). Efekt öğesinde yalnız kullanıcı seçtiyse yazılır; yoksa efektin üst bilgisindeki sabit `blend` geçerli. `add`/`screen` LİNEER ışık uzayında (efektlerle aynı kural), ötekiler Skia modu. Komutlar: `setClip {blend}`, `setText {blend}`, `setItem {blend}` (`"default"` = efektin kendi modu). Yanlış ad: "bunu mu demek istediniz".
- **`fitClip {id, mode:"fit|fill"}`:** fit = scale 1; fill = tuvali kaplayan en küçük ölçek (`max(W/w,H/h)/min(W/w,H/h)`); klibi ortalar, dönmeyi sıfırlar; keyframe'li alanda hata.
- **`applyAnimation {id, preset, kind:"in|out", durationMs=500, ease}`:** `fade · slideLeft/Right/Up/Down (yön = hareket yönü, 0,3 tuval) · zoomIn (0,5→1 / 1→1,5) · zoomOut · spin (±180°) · bounce (0,01→1,15→1) · kenBurns (tüm klip: ölçek ×1,15, x +0,02, y −0,01; kind verilmez)`. Sıradan keyframe üretir; pencerede keyframe varsa hata + `clearKeyframes` ipucu. Tek geri al adımı.
- **Değer yazma kuralı (denetçi ve tuval aynı):** alanda anahtar varsa kafadaki anahtar güncellenir (yoksa yeni anahtar); anahtar yok + Otomatik keyframe açıksa anahtar konur; yoksa düz değer. Maskede bir yol anahtarlıysa bütün maske değişiklikleri anahtar yoluna gider (`setMask` anahtarları siler).
- **Tutamaklar (`Engine\Gizmo`, saf geometri):** klip/yazı kutusu (dönüşüm, kırpma, ayna, kamera dahil), maske (köşe, gövde, yumuşaklık topuzu), kamera çerçevesi (ekran uzayı; gövde = kaydır, köşe = zoom, topuz = dönme), efekt `handles`. Yapışma: tuval merkezi/kenar/üçte bir + öteki katmanlar, eşik 6 görünüm pikseli, Alt = kapalı; Shift = 15° adım. Bir sürükleme `EditorSession.ExecuteGesture(hareketKimliği, komutlar)` ile TEK geri al adımıdır (zaman penceresi yok).

## G65: videosuz proje, untilEnd, Batch takma adı (§7'ye ek)

- **`canvas.durationMs`** (isteğe bağlı, tamsayı ms ≥ 1): VİDEOSUZ proje süresi (`vfxcli new --empty`). Yalnız doluysa yazılır (eski projeler bayt bayt aynı).
  Proje süresi = `max(canvas.durationMs, en geç biten öğe)`. Medyası yokken `durationMs` doluysa proje Compositor ile çizilir; arka plan = `canvas.background`.
  `durationMs` yoksa ve medya yoksa dışa aktarma eskisi gibi `NO_MEDIA` verir. Videosuz proje en az bir `effects` izi taşır (`new --empty` açar).
- **`untilEnd`** (efekt öğesinde, yalnız `true` ise yazılır): efekt sona kadar sürer. `envelope.holdMs` her zaman güncel tutulur:
  `holdMs = projeSonu − startMs − attackMs − decayMs` (en az 0); proje sonu `untilEnd` OLMAYAN öğelerden hesaplanır (efekt kendi sonunu uzatmaz).
  Klip efektinde (G63-b) son = klibin sonu, `startMs` kliple görelidir: `holdMs = klipUzunluğu − startMs − attackMs − decayMs` (en az 0).
  Her komut sonrası ve her dosya okumasında yeniden hesaplanır. Komutlarda: `addEffect`/`setItem` `{"untilEnd":true}`, `{"durationMs":2000}` (hold = durationMs − attack − decay; belgeye yazılmaz).
- **Batch `"as"`:** komut nesnesine `"as":"ad"` (yalnız Batch'te); sonraki args'ta tam değer `"$ad"` = o komutun `createdIds[0]`'ı, `"$$x"` = düz `"$x"`. Belgeye yazılmaz.
- **`addClip` iz seçimi:** `track` yoksa aynı türde, kilitsiz, aralığı boş en üstteki mevcut iz; yoksa yeni iz.
- **`applyAnimation`:** `kenBurns` + `amount` (1,0–2,0, varsayılan 1,15) ve `direction` (`in`|`out`); varsayılan çağrı eski keyframe'lerle aynı. `zoomIn/zoomOut` mevcut ölçeğe oranlıdır.

## G45: analysis.json (proje dosyası DEĞİL, medyanın yanında)
Ses/video analizi (vuruş, sessizlik, ses yüksekliği, sahne kesmesi, G77: müzik yapısı) proje belgesine yazılmaz; çalışma kopyasının yanında `<dosya adı>.analysis.json` olarak saklanır ve kaynak değişince yenilenir. Biçim, algoritmalar ve lint kuralları: [ANALIZ.md](ANALIZ.md). Projeye yalnız mevcut komutlar (`addMarker`, `addEffect`) yazar (`vfxcli beats --place`).

## G46: niyet komutları ve `platform` alanı (§7'ye ek)
**Niyet komutu** = temel komutların (addEffect, placePack, moveClip, setItem, splitAt, removeItem, setCanvas, fitClip) SIRAYLA çalıştığı tek komut. Gövdesi temel komutların kendi kodunu aynı çalışma belgesinde çağırır (mantık kopyalanmaz); atomiktir (hata → belge değişmez) ve geçmişte TEK adım / tek geri al. Analiz (vuruş/sessizlik) komut içinde ffmpeg ile alınmaz, medyanın `analysis.json` önbelleğinden okunur; yoksa `ANALYSIS_MISSING` ("önce analiz: vfxcli analyze / editörde ♪ Vuruşlar → Vuruşları bul").
- **`placeOnBeats`** `{effect | pack | preset (biri), every 1|2|4 (1), accentsOnly, minStrength 0–1, offsetMs (−40), fromMs, toMs, media, params, envelope, intensity, mix, label, intensityByStrength, minConfidence (0,3)}`. `pack` = `{label, items:[{effect, offsetMs…}]}` (placePack biçimi), `preset` = addEffect alanları (satır içi). Efekt vuruştan `offsetMs` önce başlar (−40: darbenin tepesi vuruşa denk gelir). Tek komutta en çok **400** öğe (aşarsa hata + "every 2 deneyin"). Aynı efektin zaten üst üste bineceği vuruş atlanır (uyarı). `intensityByStrength`: şiddet × (0,4 + 0,6 × vuruş gücü). `createdIds` yeni fx kimlikleri. Geçmiş satırı: `placeOnBeats · 32 efekt`. Tek grup, yeniden dizme ve deneme (`layer`, `replaceGroup`, `dryRun`): "G95".
- **`alignToBeats`** `{ids[] | track, edge start|end (start), maxShiftMs (150), media}`: klip/yazı/efekt öğesini (uzunluğu değişmeden) en yakın vuruşa kaydırır; vuruş `maxShiftMs`'den uzaksa öğe yerinde kalır ve uyarı yazılır; üst üste binecek taşıma uyarıyla atlanır (komşu klipler için birkaç tur denenir).
- **`snapCutsToBeats`** (G77) `{track | ids[] , maxShiftMs (120), media}`: video izindeki her KESMEYİ (bitişik iki klibin sınırı) en yakın vuruşa taşır. `ids` = kesmeyi başlatan GİREN klipler (kesme = o klibin başladığı an); hiçbiri verilmezse kilitsiz tüm video izleri. Soldaki klibin sonu, sağdakinin başı (`startMs` + kaynak başı) aynı Δ ile kayar: izde boşluk/bindirme olmaz, toplam süre aynı kalır; hız varsa kaynak Δ = proje Δ × hız (`ClipLengthMs` yukarı yuvarladığı için kaynak ucu ±2 ms aranıp uzunluk tam tutturulur); ters klipte uçlar yer değiştirir; görüntü/üretici/donmuş klipte yalnız süre değişir. Kaynakta tutamak yoksa (başta `inMs < Δ` ya da sonda `outMs + Δ > medya süresi`), hız anahtarlıysa, vuruş `maxShiftMs`'den uzaksa ya da klip 100 ms'den kısa kalacaksa o kesme taşınmaz ve uyarı yazılır (öteki kesmeler taşınır). Kesmedeki geçiş klip kimliğine bağlıdır: kesmeyle birlikte kayar, silinmez. Kilitli izde `TRACK_LOCKED` (kapsam verilmediyse kilitli iz atlanır + uyarı). Vuruşlar analiz önbelleğinden okunur (yoksa `ANALYSIS_MISSING`). Klip içi animasyon/efekt anahtarları `trimClip` varsayılanı gibi yerinde kalır. Geçmiş: `snapCutsToBeats · 3 kesme vuruşa hizalandı`. Not: vuruşları veren ses, hizalanan klibin KENDİ sesi olmamalı (klip kayınca vuruşlar da kayar); müziği ayrı ses izine koyun.
- **`cutSilences`** `{clip | media, thresholdDb (−35), minMs (400), paddingMs (120), ripple (true), dryRun}`: sessizlik aralığının iki ucunda `paddingMs` bırakılır (klip kenarına dayanan uçta pay yok); ortası `splitAt` + `removeItem` ile atılır, `ripple` ise aynı izde sonraki klipler sola kayar (diğer izler kaymaz, uyarı). Sondan başa uygulanır. Örnek: 3 sn ses + 2 sn sessizlik + 3 sn ses → 8000 − 2000 + 240 = 6240 ms. `dryRun:true` belgeyi değiştirmez, aralıkları uyarı olarak listeler (G67: dryRun geçmişe adım EKLEMEZ, Revision artmaz, `Changed` olayı atılmaz; arayüz ayrıca `SilenceCutPlanner.Plan` ile önce listeyi gösterir). Niyet komutlarının geçmiş özeti ("placeOnBeats · 32 efekt") `CommandResult.HistorySummary` ile gelir (G67; JSON çıktısında yok). Başka eşik/süre ffmpeg ile yeniden taranır.
- **`setPlatform`** `{preset reels|tiktok|shorts|youtube|square|portrait45, fit none|fill|fit (none)}`: `setCanvas` (reels/tiktok/shorts 1080×1920, youtube 1920×1080, square 1080×1080, portrait45 1080×1350) + kök `"platform": "<ad>"` alanı + (fit ≠ none ise) her klibe `fitClip`.
- **`platform` alanı:** kök düzeyde, yalnız `setPlatform` verilince yazılır (yoksa JSON eskisiyle bayt bayt aynı). Geçersiz ad okuma hatasıdır.
- **Güvenli alan tablosu** (`PlatformTable`, Engine): tuvale oran olarak örtülen kenarlar. reels/tiktok/shorts: alt **%20**, sağ **%12**, üst **%8** (Reels/TikTok/Shorts yaratıcı kılavuzlarının ortak, bilerek tutucu özeti; platformlar değiştirebilir, resmî ölçü değildir) → güvenli dikdörtgen x 0, y 0,08, w 0,88, h 0,72. youtube: her kenardan **%5** (başlık-güvenli alan geleneği). square/portrait45: pay yok (arayüz videoyu örtmez). Editörde Platform ▾ → "Güvenli alanı göster" yalnız önizlemede çizer; dışa aktarmaya girmez.

## G69: darbe karesi, vuruşlarda geçiş, "Çizgi roman" yazısı (§3 ve §7'ye ek)
**Yazı stili ek alanları** (`style`; yalnız verilince yazılır, eski projeler aynen):

| Alan | Anlam | Varsayılan / aralık |
|---|---|---|
| `halo` | `{ color, widthPx }` konturun DIŞINDA ikinci halka (kontur + halo genişliğinde çizilir, kontur ve dolgu üstte) | yok; `#FFFFFF`, 6 (0..100) |
| `tiltDeg` | stilin eğimi, derece (artı = saat yönü); öğenin `transform.rotationDeg` değerine eklenir. Tuvaldeki seçim çerçevesi bu eğimi göstermez | 0 (−45..45) |
| `in.kind: "popShake"` | `pop` gibi büyür; bitince iki kare (66,7 ms) titrer (±14 px, ±3°; yön yazı kimliğinden türer, belirlenimli). Yalnız `in` | `ms` 220, `curve` `outBack` |

Yeni hazır stil **Çizgi roman** (takma ad `comic`): Anton 220, BÜYÜK HARF, #FFD400, siyah kontur 8, beyaz halo 7, −8°, `popShake`.

- **`hitFrame`** `{atMs, clip?, freezeMs 100..10000 (400), freeze (true), look posterize|halftone (posterize), text ("POW!"; "" = yazısız), style ("comic")}`: AMV darbe karesi, TEK geri al adımı. Sırayla: `freezeFrame` (G68; sağdaki klipler `freezeMs` kayar) → donmuş parçaya `look` + `zoompunch` + `radialburst` + `flash` → videonun üstündeki boş yazı izine (yoksa yeni) yazı. `clip` yoksa `atMs`'teki en üst video klibi. Dondurma anı klibin ucundaysa bir kare içeri alınır (uyarı). Görüntü/üretici/donmuş klip dondurulmaz (uyarı). `freeze:false`: zaman çizgisi kaymaz, efektler klibin o anına konur. `createdIds` = [donmuş parça, sağ parça, …efektler, yazı]. Dikkat: dondurma sağdaki kesimleri müziğe göre `freezeMs` geciktirir.
  Örnek ("3,2 sn'de darbe karesi"): `{"command":"hitFrame","args":{"atMs":3200}}`
- **`placeTransitionsOnBeats`** `{transition, every 1|2|4|8 (4 = ölçü başı), fromMs, toMs, track, durationMs 50..10000, media, minConfidence (0,3)}`: seçilen vuruşlarda video izindeki klipleri `splitAt` ile böler ve kesimlere `addTransition` koyar; TEK geri al adımı. Vuruşa 100 ms'den yakın hazır kesme bölünmeden kullanılır; ucu 100 ms'den kısa parça üretilmez; geçişi olan kesmeye dokunulmaz; bölünen klibin sonundaki geçiş sağ parçaya taşınır. `durationMs` yoksa geçişin varsayılanı, kısa parçada parçanın %80'i. En çok **200** kesim. `track` yoksa klipleri en uzun süre kaplayan video izi. Vuruş analizi yoksa `ANALYSIS_MISSING`. Aynı klibin iki parçası arasında `fade` gözle görünmez (uyarı); ayrıca o iki parçanın aynı sesi eşit güçle karıştığından geçiş ortasında ses yükselir (müzik ayrı izdeyse videonun sesini kısın).
  Örnek ("her 4 vuruşta kaydırma geçişi"): `{"command":"placeTransitionsOnBeats","args":{"transition":"push","every":4}}`

## G60: modülatör (`modulators`) — bir sayıyı müziğe / salınıma / gürültüye bağla
Keyframe'in "otomatik" hâli: keyframe'de değeri siz zamana dizersiniz, modülatörde müzik ya da bir dalga dizer. Efekt, klip, yazı ve kamerada isteğe bağlı `modulators` dizisi (yalnız boş değilse yazılır; modülatörsüz proje JSON'u eskisiyle bayt bayt aynıdır).
```json
"modulators": [
  { "target": "params.amplitude", "source": "beat",  "amount": 18,   "beat":  { "decayMs": 180, "curve": "outQuad", "every": 1, "accentsOnly": false, "media": "md_2" } },
  { "target": "transform.scale",  "source": "level", "amount": 0.06, "level": { "band": "bass", "smoothMs": 60 } },
  { "target": "params.angleDeg",  "source": "lfo",   "amount": 12,   "lfo":   { "hz": 0.5, "shape": "sine", "phase": 0 } },
  { "target": "intensity",        "source": "noise", "amount": 0.3,  "noise": { "hz": 4, "seed": 7 } }
]
```
- **Değer** = (taban değer ya da keyframe değeri) + `amount` · sinyal(t); sonra hedefin aralığına kıstırılır (aralık dışı taban daralmaz). Sinyal `beat`/`level` için 0–1, `lfo`/`noise` için −1–1.
- **`target`**: keyframe'lenebilen yollar (`params.*`, `intensity`, `mix`, `transform.x|y|scale|rotationDeg|opacity|crop.*`, `mask.*`; kamerada `x`, `y`, `zoom`, `rotationDeg`, `shake.amp|freq`). **`volume` ve `speed` modüle edilemez** (ses ayrı karıştırılır, hız süreyi belirler). Kısa adlar okunur ve kanonik yazılır: `scale`, `rotation`, `opacity`, `x`, `y` (kamerada `scale` = `zoom`). Hedef başına en fazla bir modülatör. Geçersiz hedef: anlaşılır hata + geçerli hedefler + "bunu mu demek istediniz".
- **`beat`**: vuruş anında 1, `decayMs` (10–5000) içinde `curve` ile 0'a iner (eğri adları: `listCurves`). `every` 1/2/4 (ilk downbeat'ten sayılır), `accentsOnly`, `useStrength` (tepe vuruş şiddetiyle çarpılır). İki vuruş arası sönmüş değer; sönüm vuruş aralığından uzunsa yeni vuruş zarfı baştan başlatır.
- **`level`**: `band` full | bass (≤150 Hz) | mid | high; `smoothMs` (0–2000) tek kutuplu alçak geçiren süzgeç (atak ve bırakma aynı hızda). Zarflar analysis.json `audio.levels`'ten (docs\ANALIZ.md).
- **`lfo`**: `shape` sine | triangle | square | saw, `hz` 0,05–20, `phase` 0–1. Hepsi evre 0'da 0'dan başlayıp yükselir (sine: t=0,25/hz'de +1). **`noise`**: tohumlu yumuşak değer gürültüsü, `hz` 0,1–30 (saniyedeki yeni değer), `seed`. `System.Random` yok.
- **`media`** (beat/level): hangi medyanın analizi; verilmezse projedeki ilk ses taşıyan medya (ses medyası önce, yoksa sesi olan video). Vuruşlar klibin başlangıcı + kırpma + hız hesaba katılarak PROJE zamanına çevrilir (`ProjectAnalysis.SourceToProjectMs`); sessize alınmış iz sayılır (modülatör görsel bir efekttir).
- **Analiz yoksa** render'da hesaplanmaz: `MODULATOR_NO_ANALYSIS` uyarısı (dışa aktarma sonucunda `Warnings`; kod: `Compositor.ReadWarnings`) + sinyal 0, çökme yok. Düzeltme: `vfxcli analyze`.
- **Komutlar** (§7'ye ek): `setModulator {id, target, source, amount, beat|level|lfo|noise}` (aynı hedefe varsa DEĞİŞTİRİR; art arda aynı hedef geri alma adımında birleşir), `removeModulator {id, target}`, `clearModulators {id}`. `id` = fx_/cl_/tx_ ya da `"camera"`. `vfxcli commands` ve MCP listesinde kendiliğinden görünür.
- **Belirlenimli**: aynı proje + aynı analysis.json + aynı kare = bayt bayt aynı; sinyaller önceki kareye bağlı değildir (önizlemede atlayıp geri sarmak serbest). Modülatörlü belge hızlı (eski Renderer) yola girmez. Kod: `MyProject.Engine\Modulation\` (`ModulatorSpec`, `SignalProvider`).
- **Bilinen sınır:** `splitAt` sağ parçaya modülatörleri kopyalamaz (komut dosyası bu görevin sahipliğinde değil; BM'ye istek).

## G68: klip zamanı — donmuş parça (`freezeAtMs`), ters oynatma (`reverse`), hız rampası (§3, §5 ve §7'ye ek)

İki yeni klip alanı vardır; **yalnız kullanıldığında yazılır** (eski projeler okunup yazılınca bayt bayt aynı, `schemaVersion` 2 kalır).

- **Donmuş parça** — video izinde, video medyalı klip; `inMs/outMs/speed` yok, görüntü klibi gibi `durationMs` var:
  ```json
  { "id": "cl_3", "media": "md_1", "startMs": 2000, "durationMs": 500, "freezeAtMs": 3000, "transform": { }, "volume": 1, "fadeInMs": 0, "fadeOutMs": 0, "effects": [], "mask": null }
  ```
  `freezeAtMs` = KAYNAK zamanı (0 ≤ değer < medya süresi). Klip süresi boyunca o anın tek karesi gösterilir, sesi yoktur. `Timeline.SourceMs` hep `freezeAtMs` döner.
- **Ters oynatma** — `"reverse": true`: kaynak `[inMs, outMs)` aralığı sondan başa oynar. `SourceMs = outMs − ∫hız` (hız ve rampa aynen çalışır; klip süresi değişmez).
  Çizim ve ses, medyanın yanında hazırlanan **ters çalışma kopyasından** okunur: `<medya>.rev_<16 hex>.mp4` (yalnız seste `.m4a`); anahtar = kaynak yolu + boyutu + zamanı + kare aralığı + boyut.
  Kopya `.part`'a yazılır, kare sayısı doğrulanır, sonra taşınır; 2 saniyelik parçalar halinde kodlanır (ffmpeg `reverse` bütün kareleri bellekte tutar). Dışa aktarma ve tek kare PNG kopyayı kendisi hazırlar;
  editör arka planda hazırlar (ilerleme + İptal); hazır değilken önizleme aynı kareyi asıl kaynaktan okur (doğru ama yavaş), ters klibin sesi sessizdir.
- **Komutlar:**
  - `freezeFrame {id, atMs, durationMs 100..10000}` → klibi `atMs`'te (klibin İÇİNDE) böler, araya o anda ekranda olan kareyi gösteren donmuş parça koyar; sağ parça ve aynı izde sağdaki her şey `durationMs` kadar sağa kayar
    (hızlı klipte tamsayı yuvarlaması ±1 ms olabilir; komşuluk ve geçişler korunur). Klipteki "görünüm" efektleri (sona kadar süren, renk, vinyet, renk anahtarı…) donmuş parçaya da konur. `createdIds`: **[donmuş parça, sağ parça, (kopyalanan efektler)]**. Tek geri al.
  - `applySpeedRamp {id, ramp, fromMs?, toMs?, ripple?=true}` → klibin `speed` anahtarlarını hazır rampayla DEĞİŞTİRİR (rampalar: `slowFast` Yavaşla → hızlan, `montage` Montaj, `hero` Kahraman, `flashForward` Flaş ileri, `slowStop` Yavaşça dur, `speedIn` Hızlanarak gir; `none` kaldırır).
    Eğri klibin süresine oranla tanımlıdır; **yeni süre = kaynak süresi / ortalama hız** (hız eğrisinin altındaki alan = kaynakta kat edilen süre). `fromMs/toMs` (zaman çizgisinde) verilirse dışı sabit hızda kalır. `ripple`: sağdakiler süre farkı kadar kayar; `false` iken üst üste binerse `OVERLAP`.
    Yalnız video klibi (ses klibinde reddedilir). **Rampalı klipte ses henüz çalınmaz** (uyarı döner).
  - `setClip {id, reverse}` (video/ses klibi); `addClip {media, startMs, durationMs, freezeAtMs}` donmuş parçayı, `addClip {…, reverse:true}` ters klibi doğrudan kurar.
  - `splitAt`: donmuş parçanın iki yarısı aynı kareyi gösterir; ters klipte sol parça kaynağın üst `[kesim, outMs)`, sağ parça alt `[inMs, kesim)` kısmını alır. Ters klipte `trimClip keepContentAnimation` baş kırpmayı `outMs`'ten hesaplar.
- **describe / lint:** satırda `ters`, `donmuş kare @ kaynak 3.0 sn`; 5 sn'den uzun dondurmada `long_freeze` (BİLGİ). `frozen_frame` (donmuş görüntü) uyarısı bilerek dondurulmuş parçaları saymaz.

## G71: kaydırmadan kare dondurma — `ripple` (§7'ye ek)

Yeni belge alanı yok; iki komuta isteğe bağlı `ripple` argümanı (varsayılan `true` = G68/G69 davranışı aynen).

- `freezeFrame {…, ripple:false}` → donmuş parça sağa İTMEZ, klibin devamının **üstüne yazar**: klip `atMs`'te bölünür, donmuş parçanın altında kalan dilim atılır, kuyruk eski bitiş anında biter. Proje süresi değişmez; müzik, yazı ve sağdaki klipler yerinde kalır; kuyruktaki görüntü ve ses eskisiyle aynı anda aynı kaynağı gösterir.
  Klibin `atMs`'den sonra kalan süresi istenen `durationMs`'den kısaysa donmuş parça klibin sonunda biter (uyarı döner), kuyruk oluşmaz; kalan süre 100 ms'den azsa `OUT_OF_RANGE`. `createdIds`: **[donmuş parça, (varsa) kuyruk, (kopyalanan/bölünen efektler)]**.
- `hitFrame {…, ripple:false}` → argüman `freezeFrame`'e geçer; efektler ve yazı donmuş parçanın gerçek süresine uyar.

## G53: geçişler (`transitions`) — iki komşu klip arasındaki bağ
Video izinin nesnesinde isteğe bağlı `"transitions"` dizisi (`items`'tan sonra; boşsa YAZILMAZ: geçişsiz proje bayt bayt aynı). Kimlik `tr_N` (sayaç `idCounters.tr`, yalnız geçiş oluşturulunca yazılır; kimlik yeniden kullanılmaz).
```json
"transitions": [ { "id": "tr_1", "transition": "push", "fromClip": "cl_1", "toClip": "cl_2", "durationMs": 500, "params": { "dir": 0 }, "align": "center" } ]
```
- `fromClip` ve `toClip` aynı video izinde olmalı ve BİTİŞİK (çıkanın bitişi = girenin başı). Elle düzenlenmiş dosyada komşuluğu bozuk / klibi olmayan / aynı çifte ikinci geçiş **uyarıyla atlanır** (proje açılır); alan türü/aralığı (durationMs 50..10000, align ∈ center|start|end) hatadır.
- `params` eksiksiz tutulur (geçişin tanımındaki adlar; `@choice` sıra sayısı olarak). Geçiş kodu `BuiltIn\Transitions` içindedir; bilinmeyen kod render'da `UNKNOWN_EFFECT` hatası verir, klipler sert kesmeyle çizilir.
- Biçimin ayrıntısı ve shader yazımı: `docs\EFEKT_YAZMA.md` §15. Komutlar: `addTransition`, `setTransition`, `removeTransition`, `setTransitionAll` (`removeItem` de `tr_N` kimliğini siler).

## G59: üretici klip (`generator`) — (§3 ve §7'ye ek)

Video izindeki klibin kaynağı medya yerine **formül** olabilir. Klip nesnesinde `media` yerine `generator` bulunur (ikisi birden ya da hiçbiri → hata):
```json
{ "id": "cl_4",
  "generator": { "id": "fx_7", "effect": "gradient", "seed": 12, "params": { "kind": 0, "colorCount": 0, "color1": "#1B1464", "color2": "#F5576C" } },
  "startMs": 0, "durationMs": 5000, "blend": "screen",
  "transform": { "x": 0.5, "y": 0.5, "scale": 1 } }
```
- `schemaVersion` 2 olarak kalır; üretici içermeyen eski projeler okunup yazıldığında **bayt bayt aynıdır**.
- `generator` bir efekt öğesidir: kendi `fx_N` kimliği vardır; `params` (`@choice` sıra sayısı), `seed`, isteğe bağlı `label`, `intensity`/`mix` (yalnız 1'den farklıysa ya da keyframe'liyse), keyframe'ler ve `modulators`.
  `effect` = yerleşik üretici kodu ya da `user/<kod>`. Bilinmeyen yerleşik kod okuma hatasıdır ("geçerli üreticiler: …" + "bunu mu demek istediniz").
- **Zaman ve zarf:** `durationMs` zorunlu; shader'ın `uTime`'ı klibin YEREL zamanıdır (klip taşınınca görüntü aynı kalır). Üreticinin zarfı yoktur, klip boyunca tam güçtedir
  (`startMs`, `envelope`, öğe `blend`i yazılmaz; elle yazılırsa uyarıyla yok sayılır). Not: bölünen ya da başı kırpılan klibin yeni parçası kendi 0 anından başlar.
- **Kare boyutu = tuval.** Sonrası sıradan klip: klip efektleri → `transform` → `mask` → klip `blend`i; geçiş de bağlanabilir. Ses, hız, `inMs/outMs` yoktur.
- **Karışım:** klipte yazılan `blend` geçerlidir; `addGenerator` üreticinin dosya başlığındaki varsayılanı klibe yazar (`aurora`, `lensflare`: `screen`).
- Üretici öğesi `setParam`, `setKeyframe`, `setModulator`, `setItem` (label, intensity, mix), `randomizeParams`, `applyStyle` ile değişir; `removeItem`/`moveItem`/`setMask`/`groupItems` KLİP kimliğiyle yapılır (üretici öğesi tek başına silinip taşınamaz).
- **Komutlar:** `addGenerator {generator, startMs?=0, durationMs?=5000, track?, params?, blend?, seed?}` → `createdIds` `[cl_N, fx_N]`; `setGenerator {clip, generator}` (aynı adlı uyumlu parametreler ve keyframe'leri korunur; kimlik/tohum aynı kalır).
  `splitAt` sağ parçaya üreticinin derin kopyasını yeni `fx_N` ile verir.
- Videosuz projeye sonradan ana video eklenirse (`setMedia`) video, opak arka plan üreticisinin üstüne / ışık katmanlarının altına yeni izle yerleşir.

## G72: işaret adı — `setMarker` (§7'ye ek)

Yeni belge alanı yok: `markers[].label` (metin ya da `null`) zaten vardı.

- `setMarker {id, label}` → işaretin adını verir ya da değiştirir. `label: ""` (ya da yalnız boşluk) adı kaldırır (`"label": null`, adsız eklenen işaretle aynı). Baştaki/sondaki boşluklar atılır. İşaretin anı değişmez.
- Ad zaten aynıysa belge değişmez ve geri al adımı eklenmez. Bilinmeyen kimlik → `NOT_FOUND` + geçerli işaret kimlikleri / "bunu mu demek istediniz". Tek geri al adımı.
- `addMarker {atMs, label?}` aynen çalışır.
- Editörde: işarete (bayrağına ya da adına) çift tık → ad kutusu ("İşareti sil" düğmesi de oradadır).

## G76: kodla üretilen ses — medyanın `synth` alanı (§2'ye ek)
Ses efekti (`addSfx`, `placeSfxOnCuts`) kodla üretilir ve havuza `audio` medyası olarak girer. Medya nesnesine İSTEĞE BAĞLI `synth` alanı yazılır (yalnız kodla üretilen seste; eski projeler bayt bayt aynı, `schemaVersion` aynı):
```json
{ "id": "md_4", "kind": "audio", "path": "C:\…\sfx\whoosh_3fa9….wav", "durationMs": 900,
  "synth": { "kind": "whoosh", "params": { "durationMs": 900, "intensity": 0.8, "pan": 0, "pitch": -2, "tone": 0.5 }, "seed": 5 } }
```
- `kind`: `whoosh | impact | riser | downlifter | bassdrop | glitch | shutter | swoosh_rev`; `params` eksiksiz yazılır (sürümler arası varsayılan değişse de aynı ses çıkar; aralıklar `vfxcli sfx list`); `seed` ≥ 1.
- `path` dosyası yoksa ses motoru (karıştırıcı, dışa aktarma, önizleme) aynı yere `synth` tarifinden yeniden üretir; belirlenimli olduğu için karışım aynı kalır. Dosya `.part`'a yazılıp taşınır.
- Bozuk `synth` (bilinmeyen tür, aralık dışı ayar) yüklemede anlaşılır hata verir.
- Komutlar: `addSfx` (atMs'te bir ses), `placeSfxOnCuts` (kesme/geçiş/işaret/vuruşa); ikisi de tek geri al adımıdır.

## G83: Şeffaf video ve PNG dizisi (§2, §3 ve §7'ye ek)

Blender / After Effects'te üretilen şeffaf animasyonlar, altındaki görüntünün üstüne katman olarak konur.

### Desteklenen kaynaklar

| Kaynak | Not |
|---|---|
| WebM VP9 / VP8 (alfalı) | ffmpeg'in kendi çözücüsü alfayı atar; `libvpx-vp9` / `libvpx` gerekir ("full" derleme) |
| MOV ProRes 4444 | |
| MOV QuickTime Animation (`qtrle`) ve alfalı piksel biçimli diğer videolar (`rgba`, `bgra`, `argb`, `yuva…`, `gbrap…`) | |
| PNG dizisi | `önek + sabit uzunlukta numara + .png`, aynı klasörde en az 2 dosya (`kare_0001.png`, `kare_0002.png` …) |
| Tek PNG | eskisi gibi görüntü (foto) klibi; alfa korunur |

### Çalışma kopyası

Şeffaf kaynak `<anahtar>.alpha.mov` olarak yazılır: **FFV1, `bgra`, MOV** — kayıpsız, düz (straight) alfa, her kare anahtar kare. Alfasız videoların
kopyası ve komut satırı değişmedi (`<anahtar>.mp4`, H.264). Kare okuyucu `.alpha.mov` ekini görünce kareyi **önceden çarpılmış** (premultiplied)
hâle çevirir: `renk = round(renk × alfa / 255)`. Ters oynatma kopyası da şeffaf kalır (`.rev_<hex>.alpha.mov`).

### Proje alanları (yalnız gerektiğinde yazılır; eski projeler aynen açılır)

```json
{ "id": "md_2", "kind": "video", "path": "C:\\cache\\ab12.alpha.mov", "sourcePath": "C:\\render\\kare_0001.png",
  "durationMs": 4000, "width": 1920, "height": 1080, "hasAudio": false,
  "hasAlpha": true, "sequence": { "fps": "30/1" } }
```

- `hasAlpha`: medya şeffaf. Şeffaf ana video tuval arka planının üstüne çizilir.
- `sequence`: medya bir PNG dizisinden üretildi; `sourcePath` ilk kare, `fps` dizinin kare hızı (kesir). Ana videonun kopyası kaybolursa editör onu diziden aynı hızla yeniden üretir.

### Komut

`addMedia {"path":"C:\\render\\kare_0007.png","sequence":true,"fps":30}` — dizinin **herhangi bir** karesi verilir, dizi ilk numaradan başlar.
`fps` 1–240 (`30`, `12.5`, `"30000/1001"`; verilmezse 30). `durationMs` / `width` / `height` verilmez.

### Sınırlar

- Numarada delik varsa dizi ilk delikte durur ve uyarı verilir (`kare_0001–kare_0004 alındı; kare_0005 eksik`).
- Basamak sayısı sabit olmalı: `kare_1.png` ile `kare_10.png` aynı dizi sayılmaz.
- Bütün kareler aynı boyutta olmalı.
- Boyut videolarla aynı kurala uyar (en fazla 1920x1080 / 1080x1920, çift sayı).
- HDR **ve** şeffaf kaynakta şeffaflık atılır (uyarı verilir).
- Çalışma kopyasının boyutu içeriğe bağlıdır (1080p30 ölçümü): düz alanlı animasyonda saniyede 1 MB'ın altında, ayrıntılı görüntüde birkaç MB, gürültülü görüntüde ~100 MB.
- Kendi çıktısında alfayı 1 yapan (arka planı dolduran) bir efekt, klibe uygulanırsa şeffaflığı kapatır.

## T5-1: kodla üretilen müzik — `synth.kind` = `phonk` | `trap`
`addMusic` ile üretilen parça da havuza `audio` medyası olarak `synth` alanıyla girer (G76 ile aynı alan; `schemaVersion` aynı):
```json
{ "id": "md_2", "kind": "audio", "path": "C:\\…\\sfx\\phonk_9c1e….wav", "durationMs": 30000,
  "synth": { "kind": "phonk", "params": { "bpm": 140, "durationMs": 30000, "energy": 0.7, "key": 9 }, "seed": 3 } }
```
- `params`: `bpm` (tarza göre aralık), `key` (0..11, C = 0; hep minör), `durationMs` (8000..180000, en az 8 ölçü), `energy` (0..1). Eksiksiz yazılır.
- `path` yoksa aynı yere yeniden üretilir; yanındaki `.analysis.json` yoksa ya da bayatsa o da besteden yazılır.

## G94: katmanlar — `"layer":"free"` ve `moveToLayer` (§7'ye ek)
Yeni belge alanı yok. **Katman kuralı:** izler alttan üste çizilir; bir effects izi yalnız ALTINDAKİ her şeye uygulanır. Efekti bir videonun üstüne almak onu da etkiler, altına almak etkilemez.

**`"layer":"free"`** (`addEffect`, `placePack`, `placeCombo`; isteğe bağlı, tek değeri `free`): efekt BOŞ bir katmana konur.
- Aranan yer: en üstteki video izinin üstü ile onun üstündeki ilk yazı izinin altı. Bu aralıktaki en alttaki uygun effects izi; yoksa başka yerde BOŞ duran (kilitsiz, görünür) effects izi aralığın en üstüne taşınır; o da yoksa oraya yeni iz (uyarıda kimliği yazar).
- Uygun = kilitsiz, görünür ve o sürede boş (`startMs … startMs + zarf`). `untilEnd` efekt başladığı andan sonrasını hep doldurur. Birlikte konan efektler (paket, kombo) tek izde kalır.
- `track` ya da `clip` ile birlikte verilmez. Verilmezse eski davranış: ilk effects izi (oradakilerle üst üste binebilir).

**`moveToLayer`** `{ids, track | newTrackAt | direction, deltaMs?}`: hedefin tam biri verilir. Tek geri al adımı; öğe silinmez, kısalmaz; kimlik, keyframe, maske, modülatör, tohum ve grup aynen kalır.

| Hedef | Ne olur |
|---|---|
| `track` | Aynı türde var olan iz. Yer doluysa hemen üstüne yeni iz açılır |
| `newTrackAt` | `tracks` listesinin bu sırasına yeni iz (0 = en alt, iz sayısı = en üst); her kaynak iz için bir tane |
| `direction` `up`/`down` | Bir katman öteye. Komşu aynı tür ve boşsa içine, doluysa ötesine yeni iz; komşu başka türdeyse (ya da kilitli/gizliyse) onun ötesine geçer. Ses yalnız ses izleri, ötekiler yalnız görüntü katmanları arasında. En uçta ve izinde tekse belge değişmez, uyarı döner |

- `ids`: iz efekti, klip, yazı ya da grup (üyelerine açılır). Klibin içindeki efekt klibiyle gider, tek başına verilirse hata.
- Aynı izden gelenler birlikte kalır; seçilenlerin alt/üst sırası korunur. `deltaMs` hepsini aynı miktar kaydırır; 0'ın soluna ve efektte projenin sonuna taşacaksa kısalır (uyarı).
- Boşalan kaynak iz kalkar. Kalanlar: son effects ya da video izi, kilitli/gizli iz, ses ayarı (`volume`, `muted`, `solo`) değişmiş iz.
- Geçiş: iki klibi birlikte taşınırsa onlarla gider; yalnız biri taşınırsa kalkar ve uyarıda yazar. Kilitli kaynak ya da hedef → `TRACK_LOCKED`. `createdIds` = açılan izler.

`moveItem` (aynı zincirde sıra) ve `moveClip` (yer doluysa `OVERLAP`) değişmedi.

## G89: kombo bırakma — `placeCombo` (§7'ye ek)
Yeni belge alanı yok. Editörde "Kombo olarak kaydet…" ile saklanan içerik (efekt + yazı + ses efekti) zaman çizgisine kopyalanır.

- `placeCombo {atMs, content, label?, sourcePackId?}` → `content` biçimi: [PAKET_BICIMI.md](PAKET_BICIMI.md) "`content`". Tek geri al adımı; bırakılan öğeler tek grup olur.
- `atMs` zaman çizgisinin içinde olmalı. Dolu ize denk gelen parça boş ya da yeni ize gider, zamanı kaymaz; var olan hiçbir öğenin üstüne yazılmaz.
- Ses efekti `synth` tarifinden üretilir ve medya havuzuna girer. Artık bulunmayan efekt atlanır, uyarıda adı yazar; kalanı bırakılır.

## G95: vuruş grubu — `layer`, `recipe`, `replaceGroup`, `dryRun` (G46 `placeOnBeats`'e ek)
Dört ek de isteğe bağlıdır. Hiçbiri verilmezse `placeOnBeats` eskisiyle bayt bayt aynı sonucu verir.

**`"layer":"free"`:** konanların HEPSİ tek grup olur ve tek effects izine girer (pakette de vuruş başına değil, tek grup).
- İz: "G94"teki aralıkta (videoların üstü, yazıların altı), grubun ilk parçasından son parçasının bitişine kadar **tamamen boş**, kilitsiz, görünür effects izi; yoksa yeni iz. Parçalar kendi aralarında binebilir (efekt vuruş aralığından uzunsa).
- Grubun `label`'ı: verilen `label`, pakette yoksa paketin adı, o da yoksa `null`.
- `seed` verilmediyse her parçanın tohumu grup kimliği + vuruş anından hesaplanır: yeniden dizince aynı vuruştaki parça aynı görünür.
- Pakette bir parçası proje sonunu aşan vuruş atlanır. Pakette ortak `params`, `envelope`, `intensity`, `mix` verilmez (hata): değerler `pack.items` içine yazılır.
- `createdIds` yalnız efekt kimlikleridir; grup kimliği `beatPlans[].group`'tadır.

**`recipe`** (yalnız `"layer":"free"` ile yazılır; öteki gruplarda alan yoktur, `schemaVersion` aynıdır):
```json
{ "id": "gr_3", "label": null, "items": ["fx_7", "fx_8"], "sourcePackId": null,
  "recipe": { "command": "placeOnBeats",
              "args": { "effect": "flash", "every": 2, "layer": "free" },
              "placed": { "fx_7": "9c1f0a7be2d35410", "fx_8": "02be77ac91f3d6e8" } } }
```
- `args`: verilen argümanlar (`replaceGroup` ve `dryRun` hariç; vuruş birimleri ms'ye çevrilmiş).
- `placed`: konan her parçanın o andaki içeriğinin parmak izi (kimlik hariç bütün alanlar). "Elle değişti mi" bununla bilinir; müziğin kayması elle değişiklik sayılmaz. Alan yoksa bütün parçalar değişmiş sayılır.
- Bozuk ya da tanınmayan `recipe` hata değildir: uyarı yazılır, grup düz grup olur.
- `ungroup` tarifi siler; kopya, çoğaltma ve kombo tarif taşımaz.

**`"replaceGroup":"gr_3"`:** grubu yeniden dizer. Eski parçalar kalkar, yenileri aynı ize, zincirde aynı yere, aynı grup kimliğiyle konur; tek geri al adımı. `{"replaceGroup":"gr_3","every":4}` yeter:
- Verilmeyen argüman tariften gelir; `params` ve `envelope` alan alan birleşir; sonuç yeni tarif olur (`{"replaceGroup":"gr_3","intensity":0.6}` = hepsinin gücünü birden ayarla).
- Başka `effect`, `pack` ya da `preset` verilirse eskisinin `params`/`envelope`'u (preset ve pakette `intensity`/`mix` de) düşer, vuruş seçimi kalır.
- Elle değişen parça (ayar, zaman, keyframe; silinmiş ya da başka ize alınmış) varsa komut yine çalışır, uyarı yazar: "N parçadaki elle yapılan değişiklik silindi."
- Konacak yer çıkmazsa eski grup olduğu gibi kalır (uyarı). Hatalar: olmayan grup `NOT_FOUND`, tarifsiz grup `INVALID_VALUE`, kilitli iz `TRACK_LOCKED`.

**Plan ve `"dryRun":true`:** belgeyi değiştirmeden aynı hesap. Komut da bu planı uygular; plandaki `count` ile konan yer sayısı aynıdır. Sonuç JSON'unda `beatPlans` (yalnız bu seçeneklerden biri verilince, komut başına bir tane):
```json
"beatPlans": [ { "count": 11, "itemsPerPlace": 1, "group": "gr_3", "track": "trk_4", "editedCount": 0,
                 "places": [ { "beatMs": 500, "startMs": 460 } ],
                 "skipped": [ { "beatMs": 3000, "startMs": 2960, "reason": "sameEffect" } ] } ]
```
`reason`: `sameEffect` (aynı efekt zaten orada) | `outside` (vuruş projenin sonunda ya da sonrasında, ya da efekt orada başlardı).
**Son vuruş (G99):** tam bitişteki ya da son karenin içindeki vuruşa efekt konmaz; negatif `offsetMs` onu içeri çekse de. Böylece 12,00 sn'lik proje 12,00 kalır. `placeSfxOnCuts on=beats` aynı kuralı uygular (G106). `editedCount` yalnız `replaceGroup` ile.
Arayüz: `EditorSession.PlanBeats(args, analyses)` → `BeatPlan`; `analyses` için `BeatGridCache.Analyses(doc)` (diske her seferinde gidilmez).

## G99: elle tempo — medyanın `tempo` alanı, `setTempo` (§2 ve §7'ye ek)
Otomatik tempo yanlışsa müziğe elle tempo verilir. Alan yalnız elle verildiyse yazılır (eski projeler bayt bayt aynı, `schemaVersion` aynı):
```json
{ "id": "md_2", "kind": "audio", "path": "C:\\…\\muzik.wav", "durationMs": 24900, "tempo": { "bpm": 180.0, "firstBeatMs": 334 } }
```
- `bpm`: 30..400. `firstBeatMs`: ilk vuruşun ses dosyasının **içindeki** anı (kaynak zamanı, ≥ 0; zaman çizgisindeki değil). Vuruşlar buradan başlar, öncesine vuruş konmaz; ilk vuruş ölçü başıdır.
- `analysis.json`'a yazılmaz: yeniden analiz silmez, aynı müziği kullanan başka proje etkilenmez. Izgaranın kuruluşu: [ANALIZ.md](ANALIZ.md) "G99".

**`setTempo`** `{media, bpm, firstBeatMs?}` ya da `{media, clear:true}`; tek geri al adımı.
- Vuruş okuyan her şey aynı ızgarayı görür: `placeOnBeats` (ve planı), `alignToBeats`, `snapCutsToBeats`, `placeSfxOnCuts on=beats`, `placeTransitionsOnBeats`, `"beat:8"`, modülatörler, editördeki vuruş çizgileri, `beats`/`structure`/`moments`/`analyze` raporları.
- `firstBeatMs` verilmezse motor bulur. O zaman yuvarlak yazılmış BPM de sese göre en çok binde 5 inceltilir (uyarıda yazar); sayı aynen kalsın isteniyorsa ikisi birlikte verilir.
- Sonuç JSON'unda `tempos` (komut başına bir tane):
```json
"tempos": [ { "media": "md_2", "bpm": 128.6, "firstBeatMs": 469, "firstBeatFound": true,
              "alternativeFirstBeatMs": 236, "beatCount": 57, "staleGroups": ["gr_1"] } ]
```
- `alternativeFirstBeatMs` (yalnız varsa): neredeyse aynı kadar iyi oturan ikinci başlangıç. Efektler vuruşların arasına düşüyorsa bunu `firstBeatMs` olarak verin.
- `staleGroups`: eski tempoya göre duran vuruş grupları. Kendiliğinden oynatılmaz; `placeOnBeats {"replaceGroup":"gr_1"}` ile yeniden dizilir. Daha önce konmuş tek efektler, kesmeler ve sesler de yerinde kalır.
- `clear:true`: alan kalkar, otomatik tempoya dönülür (`"cleared": true`). Aynı tempo yeniden verilirse geri al adımı açılmaz.
- Kayıp ana video `setMedia` ile yeniden bağlanınca süre aynıysa (en çok bir kare fark) elle tempo kalır; farklıysa kalkar ve uyarı söyler (G106).
- Editörün ürettiği müzikte (`synth`) de çalışır ama uyarır: orada tempo zaten kesindir.
- Hatalar: olmayan medya `NOT_FOUND`, görüntü `INVALID_VALUE`, BPM ya da `firstBeatMs` aralık dışı `OUT_OF_RANGE`, analiz edilmemiş medya `ANALYSIS_MISSING`, sessiz video `NO_AUDIO`.

## G106: klibin dosyasını değiştirme — `replaceClipMedia` (§7'ye ek)
`replaceClipMedia {id, media, keepRange?}`; `media` havuzda olmalı (önce `addMedia`). Tek geri al adımı.
- Yerinde kalanlar: klibin kimliği, izi, başlangıcı, geçişleri, efektleri, keyframe'leri, dönüşümü, maskesi, grubu.
- `keepRange` yoksa yeni dosya başından oynar; `true` ise `inMs`/`outMs` korunur (dosyaya sığmazsa aralık sola kayar).
- Yeni dosya kısaysa klip kısalır, arkasındakiler kaymaz. Ses solması yeni süreye iner, klibin bitişinden sonra başlayan klip efekti kalkar, sonundaki geçiş komşuluk bozulduğu için kalkar; hepsi uyarıda yazar.
- Video → görüntü: ekrandaki süre aynı kalır; hız, ters oynatma, donma ve ses ayarı (keyframe ve modülatörleriyle) düşer. Görüntü → video: başından, en çok eski süre kadar. Donmuş parça donmuş kalır.
- Eski dosya havuzda kalır; başka klip kullanmıyorsa `removeMedia` ile çıkarılır.
- Hatalar: olmayan klip ya da medya `NOT_FOUND`; üretici klibi ya da ize uymayan tür `INVALID_VALUE`; kilitli iz `TRACK_LOCKED`.
```json
"replacedClips": [ { "clip": "cl_1", "oldMedia": "md_1", "media": "md_3", "oldDurationMs": 8000, "newDurationMs": 5000, "shortened": true } ]
```
