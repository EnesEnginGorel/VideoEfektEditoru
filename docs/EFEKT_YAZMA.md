# Efekt yazma kılavuzu

> Video Efekt Editörü'nde bir efektin **tek ve bağlayıcı tanımı**. İnsanlar ve yapay zekâ araçları (LLM) efekt yazarken
> yalnızca bu belgeyi okusun; motor (`MyProject.Effects`) bu kurallara göre çalışır.
> Biçim sürümü: `schemaVersion: 1`.

## 1. Efekt nedir?

Efekt, her piksel için çalışan küçük bir fonksiyondur: **renk = f(konum, zaman, parametreler)**.
Kodu Skia'nın shader dili **SkSL** ile yazılır (GLSL'e çok benzer). Her efekt **tek bir `.sksl` dosyasıdır** ve üç kısımdan oluşur:

1. **Üst bilgi:** dosyanın en başında `/*{ ... }*/` arasında JSON.
2. **Uniform'lar:** motorun verdiği standart değerler + yanında `// @` işaretleri olan kullanıcı parametreleri.
   Arayüzdeki kaydırıcılar ve renk seçiciler bu işaretlerden **kendiliğinden** oluşur.
3. **Kod:** `half4 main(float2 p)` — `p` pikselin konumu, dönüş değeri o pikselin rengi.

Temel desen **dalga × zarf**: zarf (`uEnv`, 0–1) efektin *ne zaman ve ne kadar güçlü* olduğunu söyler ve motor tarafından
hesaplanır; shader yalnızca *nasıl* görüneceğini (dalga, gürültü, kayma) yazar ve sonucu `uEnv * uIntensity` ile ölçekler.

## 2. Tam örnek

```glsl
/*{
  "schemaVersion": 1,
  "code": "shake",
  "name": "Sarsıntı",
  "category": "Darbe",
  "description": "Görüntüyü sönümlü bir titreşimle sarsar; darbe ve patlama anları için.",
  "blend": "normal",
  "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" }
}*/
// Görsel: tepe anında görüntü 'amplitude' kadar titrer, uEnv düştükçe durulur.
uniform shader image;
uniform float2 uResolution;
uniform float uTime;
uniform float uEnv;
uniform float uIntensity;
uniform float amplitude;   // @label "Genlik (px)" @unit px @min 0 @max 80 @default 12 @desc "Tepe anındaki en büyük kayma."
uniform float frequency;   // @label "Frekans (Hz)" @min 1 @max 40 @default 14 @desc "Saniyedeki salınım; yüksek = sert titreme."

half4 main(float2 p) {
    float a = amplitude * uEnv * uIntensity;
    float2 off = float2(sin(6.2831853 * frequency * uTime),
                        sin(6.2831853 * frequency * 1.37 * uTime + 1.7)) * a;
    float2 c = uResolution * 0.5;
    float s = 1.0 + 2.0 * a / min(uResolution.x, uResolution.y);   // kenarda boşluk görünmesin diye büyüt
    return image.eval(c + (p - c) / s + off);
}
```

## 3. Üst bilgi (JSON)

| Alan | Zorunlu | Açıklama |
|---|---|---|
| `schemaVersion` | evet | Şimdilik `1` |
| `code` | evet | Kalıcı anahtar, `^[a-z][a-z0-9_]*$` (ör. `shake`, `film_grain`). Projeler efekte bununla başvurur; değiştirme. |
| `name` | evet | Görünen ad (Türkçe olabilir) |
| `category` | evet | Sırayla: `Darbe`, `Renk`, `Bozulma`, `Doku`, `Çerçeve`, `Işık`, `Genel` (bilinmeyen kategori "Genel" altında gösterilir) |
| `description` | evet | Bir cümle: gözle ne olur, ne zaman kullanılır |
| `blend` | evet | `normal`, `add`, `screen`, `multiply` — efektin çıktısı kareye nasıl konur (aşağıda "Karışım modu") |
| `envelope` | evet | Varsayılan zarf: `attackMs`, `holdMs`, `decayMs` (tamsayı ms), `curve` (sönüm eğrisi); isteğe bağlı `attackCurve`, `holdPulse` (aşağıda "Zarf eğrileri") |
| `intensityMax` | hayır | (G70) "Güç"ün (`uIntensity`) görüntüyü hâlâ değiştirdiği en büyük değer, 1–4 (yoksa 4). Karışım oranını `clamp(uEnv * uIntensity, 0.0, 1.0)` ile hesaplayan efektte `1` yazın: arayüz kaydırıcıyı orada bitirir, komutlar daha büyüğünü `INTENSITY_SATURATED` uyarısıyla kabul eder |
| `source`, `license` | dış kaynaktan alındıysa | Ör. `"https://..."`, `"MIT"` |

- JSON içinde `*/` geçemez (yorumu kapatır).
- Zamanlar hep **tamsayı milisaniye**, alan adı birimiyle biter (`...Ms`).

### Karışım modu (`blend`)

`normal` efektte shader'ın döndürdüğü renk **karenin yerine geçer** (efekt kareyi değiştirir). Diğer üçü **overlay**'dir:
shader **siyah zeminde** ışık (ya da renk) üretir, motor onu girdinin **üstüne** bu formülle bindirir (`k` = kare, `ı` = shader çıktısı, 0–1):

| `blend` | Formül | Gözle | Ne zaman |
|---|---|---|---|
| `normal` | `ı` | Kare değişir (bükme, renk ayarı…) | Çoğu efekt |
| `add` | `k + ı` | Parlaklık toplanır, beyaza doyar: "patlama" | Flaş halkası, kıvılcım, hız çizgisi |
| `screen` | `1 − (1−k)(1−ı)` | Hiç 1'i aşmaz, yumuşak aydınlatır | Işık sızıntısı, sis, parıltı |
| `multiply` | `k · ı` | Yalnız karartır; beyaz = etkisiz | Gölge, renk filtresi |

- Overlay efekti `image`'ı **kullanmak zorunda değil** (yine de `uniform shader image;` satırı kalsın); siyah = etkisiz (`add`/`screen`),
  beyaz = etkisiz (`multiply`). Alfa yok: `half4(ışık, 1.0)` döndür.
- `uEnv = 0` iken çıktı **siyah** olmalı (multiply'da beyaz) → kare bayt bayt aynı kalır.
- Karıştırma (Mix) opaklığı overlay'de ışığın gücünü ölçekler: `add` → `k + Mix·ı`.

```glsl
/*{ ..., "category": "Işık", "blend": "add", ... }*/
uniform shader image;            // bildirilir ama okunmaz
uniform float2 uResolution;
uniform float uEnv;
uniform float uIntensity;
uniform float uScale;
uniform half3 color;   // @color @label "Renk" @default #FFD9A0 @desc "Işığın rengi."

half4 main(float2 p) {
    float d = length(p - uResolution * 0.5);                      // merkeze uzaklık
    float R = 200.0 * uScale;                                     // 1080p'de 200 px
    float glow = exp(-d * d / (R * R));                           // merkezde 1, dışa doğru yumuşakça 0
    return half4(color * half(glow * uEnv * uIntensity), 1.0);   // uEnv = 0 → siyah → kare değişmez
}
```

### Zarf eğrileri (`curve`, `attackCurve`, `holdEndLevel`, `holdCurve`, `holdPulse`)

`A = attackMs, H = holdMs, D = decayMs`. Zarf üç parçadır ve **yükseliş ile sönüm AYRI eğridir**:

```json
"envelope": { "attackMs": 40, "holdMs": 120, "decayMs": 300,
              "curve": "exp",                // SÖNÜM eğrisi (eski ad; anlamı değişmedi)
              "attackCurve": "outQuad",      // YÜKSELİŞ eğrisi (yoksa outQuad = 1−(1−x)²)
              "holdEndLevel": 1,             // tutmanın SONUNDAKİ güç, 0–1,25 (yoksa 1 = düz tutma)
              "holdCurve": "linear",         // tutmada güç 1'den holdEndLevel'e bu eğriyle gider (yoksa linear; seviye 1 iken etkisiz)
              "holdPulse": { "hz": 6, "depth": 0.4, "shape": "sine" } }   // tutmada nabız (yoksa düz tutma)
```

- **Yükseliş** `x: 0→1`: değer = `P_a(x)` (`P_a` = `attackCurve` eğrisinin ilerlemesi). Varsayılan `outQuad`: hızlı başlar, tepeye yaklaştıkça yavaşlar (vuruş hissi).
  Tepe 0 ms'de değil, **33–67 ms'de** olmalı: gerçek darbelerde tepe 1–2 kare sonra gelir.
- **Tutma eğrisi:** `holdEndLevel = L` (varsayılan 1) iken tutma boyunca taban güç `1 + (L − 1)·P_h(x)` olur (`x` = tutmada geçen oran, `P_h` = `holdCurve`).
  Gözle: `L = 0,5` ise tutma tepeden yarı güce iner (ör. kısa bir patlama sonrası "yaslanan" ses/ışık gibi), `L > 1` ise tutma boyunca güçlenir.
  `L = 1` iken tutma eski gibi düz `1`'dir (sonuç bit bit aynı; `holdCurve` yazılmış olsa bile etkisiz). Sönüm tutmanın son seviyesinden başlar.
- **Tutma (nabızsız):** düz `1` (ya da yukarıdaki taban). Nabızlı: `sine` → `1 − depth·(0,5 − 0,5·cos(2π·hz·t))` (tepeden başlar, `depth` kadar iner, gözle: yumuşak gidip gelme);
  `square` → `1 − depth·(frac(hz·t) ≥ 0,5 ? 1 : 0)` (yanıp sönme). `t` = tutmanın başından saniye.
  Nabız tutma tabanının **üstüne biner**: değer = `taban × nabız` (taban 1 iken yalnız nabız, eskisi gibi).
- **Sönüm** `u: 0→1`: değer = `v_son · (1 − P_d(u))`; `v_son` = tutmanın SON değeri (nabız ortasında bitse de sönüm **sıçramadan** başlar; nabızsız ve `holdEndLevel = 1` iken `v_son = 1`).
  `P_d` = `curve` eğrisi. Eski dört ad (`exp`, `linear`, `smooth`, `bounce`) bugüne kadarki ifadeleriyle hesaplanır (sonuçlar bit bit aynı).
- **Sınırlar:** `holdEndLevel` ∈ [0, 1,25]; `hz` ∈ [0,5, 15], `depth` ∈ [0, 1], `shape` ∈ {`sine`, `square`}; sınır dışı → Türkçe hata + geçerli aralık.
  *Neden 15 Hz?* 30 kare/sn'de saniyede 15'ten hızlı nabız kareler arasına düşer (Nyquist: örnekleme hızının yarısı), ekranda görünmez.
- **Aşma ve kırpma:** `back` / `elastic` eğrileri 1'in üstüne (ya da 0'ın altına) taşar. `uEnv` en sonda `[0, 1,25]` aralığına kırpılır
  (vuruşta en çok %25 "fazla"); shader `uEnv` 1'i geçebilir diye yazılmalı (ör. `mix` değil çarpan olarak kullan; çıktıyı kırp).

**Eğri adları** (büyük/küçük harf duyarlı, tam eşleşme; yanlış ad → `bilinmeyen eğri 'outexpo'. Bunu mu demek istediniz: outExpo? Geçerli adlar: …`): 5 klasik + 10 aile × `in` / `out` / `inOut`. Formüller
glsl-easings (MIT, `docs\LISANSLAR.md`) ile aynı matematiktir. `in` = yavaş başlar, `out` = yavaş biter, `inOut` = ikisi; `in(u) = 1 − out(1 − u)`.

| Ad | Formül (kısa) | Gözle ne yapar |
|---|---|---|
| `linear` | `x` | Sabit hızla; mekanik |
| `smooth` | `x²(3−2x)` | Yumuşak başlar, yumuşak biter (smoothstep) |
| `exp` | `(e^(−ln100·x) − 0.01)/0.99` (sönüm olarak) | Hızlı düşer, uzun kuyruk — darbe, flaş |
| `bounce` | `exp(x)·|cos(3πx)|` (sönüm olarak) | Sönerken iki kez seker (eski eğri; Penner `outBounce` DEĞİL) |
| `step` | `0`, sonda `1` | Parça boyunca durur, sonda birden atlar |
| `inSine` `outSine` `inOutSine` | `1−cos(xπ/2)`, `sin(xπ/2)` | En yumuşak ivme; neredeyse doğrusal |
| `inQuad` `outQuad` `inOutQuad` | `x²`, `1−(1−x)²` | Hafif ivme. `outQuad` = varsayılan yükseliş |
| `inCubic` `outCubic` `inOutCubic` | `x³`, `1−(1−x)³` | Belirgin ivme |
| `inQuart` `outQuart` `inOutQuart` | `x⁴`, `1−(1−x)⁴` | Sert ivme |
| `inQuint` `outQuint` `inOutQuint` | `x⁵`, `1−(1−x)⁵` | Çok sert ivme |
| `inExpo` `outExpo` `inOutExpo` | `2^(10x−10)`, `1−2^(−10x)` | Bir uç neredeyse durağan, öteki fırlar |
| `inCirc` `outCirc` `inOutCirc` | `1−√(1−x²)`, `√(1−(x−1)²)` | Çeyrek daire; dik köşeli |
| `inBack` `outBack` `inOutBack` | `c₃x³−c₁x²`, `1+c₃(x−1)³+c₁(x−1)²` (c₁ = 1,70158) | `out` hedefi ~%10 aşıp döner (yaylı kapı); `in` önce biraz geri çekilir |
| `inElastic` `outElastic` `inOutElastic` | `2^(−10x)·sin((10x−0,75)·2π/3)+1` | Lastik gibi hedefin iki yanında salınıp oturur |
| `inBounce` `outBounce` `inOutBounce` | parçalı parabol (3 sekme) | Top yere düşüp üç kez zıplar ve durur |

**Özel eğri:** `cubic-bezier(x1, y1, x2, y2)` — CSS ile aynı yazım (ondalık nokta, boşluklar serbest). Eğri (0,0)'dan (1,1)'e gider; `(x1,y1)` başlangıcı,
`(x2,y2)` bitişi çeker (eğri tutamaklardan geçmez, onlara doğru bükülür). `x1`, `x2` ∈ [0, 1] (zaman geri gidemez), `y1`, `y2` ∈ [−1, 2] (aşmak serbest).
Örnekler: `cubic-bezier(0.25, 0.1, 0.25, 1)` (CSS `ease`), `cubic-bezier(0.42, 0, 0.58, 1)` (`ease-in-out`), `cubic-bezier(0.3, -0.5, 0.7, 1.5)` (geri çekilip aşar).
Çözücü sabit adımlıdır (belirlenimli).

## 4. Standart uniform'lar (motor verir)

Yalnızca kodda **kullandıklarını** bildir. İsimler sabittir; `u` + büyük harfle başlayanlar ve `shader` tipindekiler
kullanıcı parametresi sayılmaz.

| Uniform | Tip | Anlamı |
|---|---|---|
| `image` | `shader` | Girdi kare (zincirdeki önceki efektin çıktısı). `image.eval(p)` — `p` **piksel** |
| `uResolution` | `float2` | Kare boyutu (px) |
| `uTime` | `float` | Efektin yerel zamanı (sn); efekt başlayınca 0 |
| `uDuration` | `float` | Efektin toplam süresi (sn) |
| `uProgress` | `float` | `uTime / uDuration`, 0→1 |
| `uEnv` | `float` | Zarf değeri 0–1,25 (aşmalı eğrilerde 1'i geçebilir, bkz. "Zarf eğrileri") |
| `uIntensity` | `float` | Şiddet çarpanı (varsayılan 1) |
| `uSeed` | `float` | Bu efekt örneğinin tohumu |
| `uFrame` | `float` | Küresel kare numarası |
| `uScale` | `float` | `uResolution.y / 1080` (çok geçişli efektte HER geçişte KARE'nin oranı; bkz. §14) |
| `uPassScale` | `float` | Yalnız çok geçişli efektte (§14): bu geçişin ölçeği (1, 0.5, 0.25 ya da 0.125). Tek geçişli efektte kullanma |

## 5. Kullanıcı parametreleri

Uniform satırının sonundaki `//` yorumuna işaretler yazılır:

```glsl
uniform float shift;   // @label "Kayma (px)" @unit px @min 0 @max 60 @default 10 @desc "Kanalların uzaklığı."
uniform float angle;   // @label "Açı (°)" @min 0 @max 360 @default 0 @desc "Kayma yönü; 0 yatay, 90 dikey."
uniform half3 color;   // @color @label "Renk" @default #FFF2C0 @desc "Flaşın rengi."
```

| İşaret | Anlamı | Yoksa |
|---|---|---|
| `@label "..."` | Arayüzdeki ad (birimiyle) | uniform adı |
| `@min`, `@max` | Kaydırıcı aralığı | 0, 1 |
| `@default` | Başlangıç değeri (ondalık **nokta**: `0.5`) | `@min` |
| `@desc "..."` | Bir cümle açıklama — **mutlaka yaz**, LLM'ler ve kullanıcı bundan anlar | boş |
| `@unit px` | Değer **1080p pikseli**; motor shader'a vermeden `uScale` ile çarpar | ölçeklenmez |
| `@color` | `half3`/`float3` renk seçici, `@default #RRGGBB`; shader'a 0–1 aralığında gelir | — |
| `@choice "A\|B\|C"` | **Seçim** (G57): `float` uniform, değer = seçenek sırası (0'dan). Aralık kendiliğinden 0..n−1; `@min`/`@max` yazılıp çelişirse hata. `@default` sıra ya da seçenek adı. Ayrıntı: §13 | — |
| `@int` | **Tamsayı** (G57): kaydırıcı 1'er adım atar (adet gibi). Shader yine `float` görür; motor aşağı yuvarlayarak verir. `@min`/`@max`/`@default` tamsayı olmalı | ondalık |
| `@group advanced` | **Gelişmiş** (G57): parametre denetçide "Gelişmiş ▸" bölümünde durur (kapalı başlar) | ana ayar |
| `@dice 0.2 0.8` | **Zar aralığı** (G57): 🎲 Zar bu parametre için bu aralıktan değer üretir (`@min`/`@max` içinde olmalı) | zar dokunmaz |
| `@showIf "p=1"` | **Koşullu ayar** (G80): yalnız koşul sağlanırken çalışır; değilse satır kilitli görünür. Ayrıntı: §5.1 | her zaman açık |

Desteklenen tipler: `float` (kaydırıcı; `@int` ile tamsayı, `@choice` ile seçim), `@color` ile `half3`/`float3`. Diğerleri (`int`, `float2` …) şimdilik hata verir: tamsayı için `uniform float` + `@int` yaz (§13).

### 5.1 `@showIf` — yalnız bir moda bağlı ayarlar (G80)

Bazı ayarlar yalnız belirli bir seçimde görüntüyü değiştirir (ör. merkez noktası yalnız "Işınsal" şekilde). Kullanıcı kaydırıcıyı oynatıp
hiçbir şey görmesin diye satırına koşulu yaz:

```glsl
uniform float origin;  // @choice "Otomatik (üst + sol)|Nokta" @label "Kaynak" @default 0
uniform float sx;      // @label "Kaynak X" @min 0 @max 1 @default 0 @showIf "origin=1" @desc "Işığın girdiği noktanın yatay yeri."
```

| Yazım | Ayar ne zaman çalışır |
|---|---|
| `@showIf "shape=1"` | `shape` 1 iken |
| `@showIf "shape=1\|2"` | `shape` 1 ya da 2 iken |
| `@showIf "angleDeg!=0\|180"` | `angleDeg` 0 ve 180 DEĞİLken |

- Sol taraf **aynı efektin** sayı ya da seçim parametresidir; seçimde ad değil **sıra numarası** yazılır (0'dan).
- Kendine başvurma, zincir (koşulu olan bir parametreye bağlanma), renk parametresine bağlanma, aralık dışı değer ve hep doğru / hep yanlış koşul hatadır.
- Arayüzde satır **gizlenmez**: soluk ve kilitli durur, altında "Yalnız Kaynak = Nokta iken çalışır" yazar; seçim değişince hemen açılır.
  Kontrol eden parametre anahtarlıysa (◆) o anki değere bakılır.
- Koşul **yalnız arayüzü ve uyarıları** etkiler: render, komutlar, keyframe'ler ve kayıtlı projeler aynen çalışır.
- `vfxcli catalog` / MCP efekt bilgisi parametrede `showIf` alanını verir. `addEffect` / `setParam` / `addGenerator` ile o an etkisiz bir parametre
  yazılırsa komut uygulanır ve sonuçta `PARAM_INACTIVE: …` uyarısı döner (hata değil).
- Koşul bir parametrenin **görüntüyü gerçekten değiştirmediği** yerde kullanılır. Yalnız bazı değerlerde ya da renklerde zayıflıyorsa koşul yazma, `@desc`'te söyle
  (renk parametresi olan efektte doygun renklerle de dene: `flash` merkez noktası "Tam ekran"da açık renkte etkisiz görünür ama `#FF0000`'da fark eder, bu yüzden koşulsuzdur).

## 6. Hazır yardımcılar (her efektin başına otomatik eklenir — yeniden tanımlama)

| Fonksiyon | Ne yapar |
|---|---|
| `float hash12(float2 p)` | (x,y) → [0,1) sözde rastgele; aynı girdi = aynı çıktı |
| `float noise2(float2 p)` | Pürüzsüz değer gürültüsü 0–1 |
| `float2 rotate2(float2 v, float a)` | Vektörü `a` radyan döndürür |
| `float sdCircle(float2 p, float r)` | Daireye işaretli uzaklık (<0 içeride) |
| `float sdRing(float2 p, float r, float w)` | Halkaya işaretli uzaklık |
| `float sdBox(float2 p, float2 b)` | Kutuya (yarı boyut `b`) işaretli uzaklık |
| `half luma(half3 c)` | Algısal parlaklık (Rec.709) |
| `float imod(float x, float m)` | `x`'in `m`'e bölümünden kalan (tam sayı değerli float'larla, GPU'da da kayıpsız); bkz. §12 |
| `float hashI12(float2 p)` | (x,y) → [0,1) sözde rastgele; **GPU ve CPU'da bit eşit** (tamsayı aritmetiği). `hash12` yerine bunu tercih et; bkz. §12 |
| `float hashI11(float n)`, `float hashI11u(float n)` | Tek tamsayıdan hash: `[0,1)` ya da ham 0–4092 tamsayı (bit alanlarına bölmek için; ucuz) |
| `float lightCeil(float g)` | Yumuşak tavan `g/(1+0.5g)`; bkz. §12 |
| `float3 heatRamp(float u, float3 tone)` | Sıcaklık rampası: `u` 0–1 → koyu kırmızı…turuncu…sarı…beyaz (ana ton `tone`); bkz. §12 |
| `float lightProfile(float d, float r1, float r2, float h)` | Plato + omuz çekirdek (`r1`) + geniş sönük hale (`r2`, ağırlık `h`) |

## 7. Kurallar (motor bunlara güvenir)

1. **Güç `uEnv * uIntensity` ile ölçeklenir.** `uEnv = 0` iken efekt görüntüyü değiştirmemeli.
2. **Belirlenimlilik:** rastgelelik yalnızca `hash12(... + uSeed)` ve her karede değişecekse `uFrame` ile. Aynı girdi + ayar + zaman = aynı çıktı.
   Döngü sayacı gibi bir tamsayıdan (parçacık `i`) ucuz sayı gerekiyorsa altın oran dizisi de olur: `fract(i * 0.618034 + tohum)`
   (`hash12`'den ~3 kat hızlı, 0–1'e eşit dağılır; bkz. `sparks`).
3. **Çözünürlükten bağımsızlık:** piksel cinsinden parametreye `@unit px` koy; kodun içine gömülü piksel sabitlerini `uScale` ile çarp
   (`float block = 16.0 * uScale;`). Oransal konum için `float2 uv = p / uResolution;` (0–1, sol üst 0,0, **y aşağı**).
4. **Döngüler sabit sınırlı:** `for (int i = 0; i < 8; i++)`. Sınırı uniform olamaz.
5. Kareler opaktır; `half4` döndür ve alfayı 1 bırak (`c.a` girdiden gelir). (İstisna: alfa ÜRETEN efekt — bkz. §16.)
6. Her formülün yanına kısa bir Türkçe yorumla **gözle ne olduğunu** yaz.

## 8. GLSL / ShaderToy'dan çeviri

| GLSL | SkSL |
|---|---|
| `vec2/vec3/vec4` | `float2/float3/float4` (`half*` renk için) |
| `void mainImage(out vec4 o, in vec2 fragCoord)` | `half4 main(float2 p)` ve `return` |
| `texture(iChannel0, uv)` | `image.eval(uv * uResolution)` |
| `iResolution.xy`, `iTime` | `uResolution`, `uTime` |
| `fragCoord` (y **yukarı**) | `float2(p.x, uResolution.y - p.y)` |
| `uniform sampler2D` | `uniform shader` |

Çok geçişli (Buffer A/B) ShaderToy efektleri tek dosyaya çevrilemez. ShaderToy'un varsayılan lisansı CC BY-NC-SA 3.0'dır:
alırsan `source` ve `license` alanlarını doldur.

Otomatik dönüştürme (Shader editörü → "GLSL'den dönüştür…"), neyin çevrildiği/uyarı verdiği ve lisans notu: `docs\GLSL_DONUSTURME.md`.

## 9. Hata mesajları

Derleme hatası satır numarası **senin dosyandaki satırdır** (üst bilgi dahil). Sık görülenler:
- `unknown identifier 'x'` — tanımsız değişken ya da bildirilmemiş uniform.
- `'pos' parametresinin tipi (float2) henüz desteklenmiyor` — §5'teki tiplerden birini kullan.
- Yardımcı fonksiyon adını (§6) yeniden tanımlamak hata verir.

## 10. LLM için kontrol listesi

- [ ] Dosya `/*{` ile başlıyor, JSON geçerli, `code` küçük harf ve eşsiz
- [ ] Her kullanıcı parametresinde `@label`, `@min`, `@max`, `@default`, `@desc`; pikseller `@unit px`
- [ ] Güç `uEnv * uIntensity` ile çarpılıyor; `uEnv = 0` → görüntü değişmiyor
- [ ] Rastgelelik yalnız `hash12`/`noise2` (ya da sayaç için `fract(i * 0.618034 + tohum)`) + `uSeed`/`uFrame`
- [ ] Döngüler sabit sınırlı, yardımcı adları yeniden tanımlanmamış
- [ ] Işık efekti (parlama, halka, kıvılcım, sızıntı) → `blend` `add` ya da `screen`; shader siyah zeminde ışık döndürüyor, `uEnv = 0` → siyah
- [ ] Yalnız bir modda çalışan ayarın satırında `@showIf` var; hiçbir ayar etkisiz ve aralığının büyük bölümü ölü değil (`check-effect` uyarılarına bak)
- [ ] Parametre adı SkSL yerleşik fonksiyonuyla çakışmıyor (ör. `degrees`, `radians`, `sin`, `step`, `mix` yasak: "symbol already defined" hatası verir)
- [ ] Geniş bulanıklık / parıltı / ışık huzmesi gerekiyorsa **çok geçişli** yaz (§14): bulanıklığı küçük dokuda yap, son geçiş `scale` yazmasın; küçük geçişte piksel uzunluğunu `uPassScale` ile çevir
- [ ] Çok geçişli efektte: her geçiş yalnız kendi `uniform shader`'larını bildiriyor (`image` + `in=` adları), son geçiş tam çözünürlükte, `uEnv = 0` → kare aynen (motor ara geçişleri hiç çalıştırmaz)

## 11. Yerleşik efektler

`MyProject.Effects\BuiltIn\<code>.sksl` — örnek olarak okunabilir; her birinin başında formülün gözle ne yaptığı yazılıdır.

| code | Ad | Ne yapar |
|---|---|---|
| `shake` | Sarsıntı | Görüntüyü sönümlü bir titreşimle sarsar. |
| `flash` | Flaş | Ekranı bir anlığına flaş rengine boyar, hızla söner. |
| `rgbsplit` | RGB Kayma | Kırmızı/yeşil/mavi kanalları birbirinden ayırır (renkli kenar saçaklanması). |
| `zoompunch` | Zoom Vuruşu | Görüntü merkeze doğru bir anda yakınlaşıp geri çekilir. |
| `hitshake` | Darbe Sarsıntısı | (Darbe · K1) **Çok geçişli.** `shake`in yeni sürümü: tohumlu gürültüyle konum + dönme + yakınlaşma, tepe ilk karede, hız yönünde bulanıklık, ayna kenar; Karakter Düzgün · Sinirli · Sıçrayan. ≈ 110 ms |
| `zoomhit` | Zoom Vuruşu (yaylı) | (Darbe · K1) **Çok geçişli.** `zoompunch`ın yeni sürümü: 3 karede tepe, yayla bir kez aşıp tam 1,0'a oturur, hızla orantılı zoom bulanıklığı. ≈ 130 ms |
| `impactframe` | Darbe karesi | (Darbe · K1-2) 2 karelik (ayarlanır) sert kare: Siyah-beyaz eşik · Ters renk · Çizgi · İki renk; konturlu, isteğe bağlı merkezden ışınlar; bitince kare aynen. (G102) Yumuşak eşik, kontur gücü, parlak yer için üçüncü renk, Ters renkte "Rengi koru" (sıcak palet turkuaza dönmez); stiller "Kâğıt ve mürekkep", "Siyah + kırmızı + parlak". Varsayılan çıktı değişmedi. ≈ 98 ms |
| `rgbhit` | Renk kayması (vuruş) | (Darbe · K1-2) `rgbsplit`in vuruş sürümü: yönlü + radyal (köşede güçlü) karışımı, tepe genişliğin %0–1,5'i, yeşil ters yönde küçük pay, ayna kenar, ≤ 6 karede toparlanır. ≈ 70 ms |
| `motionblur_smooth` | Yön bulanıklığı (pürüzsüz) | (Bozulma · T4-1) **Çok geçişli.** `motionblur`ın hayalet kopyasız sürümü: 6×6×6 okuma, lineer ışık, ayna kenar. ≈ 130 ms |
| `zoomblur_smooth` | Yakınlaşma bulanıklığı (pürüzsüz) | (Darbe · T4-1) **Çok geçişli.** `zoomblur`ın hayalet kopyasız sürümü: oranlı (geometrik) adımlar, merkez tutamağı. ≈ 125 ms |
| `streak` | Anamorfik çizgi | (Işık · T4-1, T4-2) **Çok geçişli.** Koyu çevredeki küçük parlak kaynaklardan yatay ışık çizgisi: ortası beyaza yakın, uçları renkli, uca doğru incelir ve söner. ≈ 100 ms |
| `rimlight` | Kenar ışığı | (Işık · T4-2) **Çok geçişli.** Işık yönüne bakan kenarda renkli ışık: saydam klipte alfadan, opak karede parlaklık kenarından; düz alan ve gürültü ışımaz. ≈ 90 ms |
| `look` | Görünüm | (Renk · G102) **Çok geçişli.** Bütün videonun kimliği tek efektte: gölge ve ışık rengi ayrı, kontrast, doygunluk, gama, uç parlama, keskinlik, sürekli hafif renk ayrışması, gren, daire vinyet; 8 stil. Videonun tamamına, en üst katmana konur; vuruşta yalnız "Renk ayrışması"na anahtar kare verin. ≈ 81 ms (gama ≠ 1 iken ≈ 91) |
| `cellglitch` | Kare hücre glitch | (Bozulma · G102) Rastgele birkaç kare hücre her yöne kayar, birkaç karede yerine oturur; gerisi okunur kalır. ≈ 71 ms |
| `tear` | Yırtık bant | (Bozulma · G102) Tek yatay bant yana kayar, üst kenarında ince parlak çizgi; yer rastgele ya da sabit. ≈ 54 ms |
| `ghosttrail` | Hayalet iz | (Darbe · G102) Büyümüş iki soluk kopya "screen" ile biner ve söner; yalnız aydınlatır. ≈ 41 ms |
| `lightsweepfx` | Işık bandı | (Işık · G102) (screen) Eğik ışık bandı efekt süresince kareyi süpürür; `lightsweep` geçişinin efekt kardeşi. ≈ 61 ms |
| `exposure` | Pozlama Vuruşu | Renkleri çarparak bir an parlatır; açık yerler beyaza patlar. |
| `colorgrade` | Parlaklık / Kontrast / Doygunluk | Üç klasik renk ayarını tek adımda uygular. |
| `hueshift` | Ton Kaydırma | Tüm renkleri renk çemberinde döndürür (parlaklık ve doygunluk aynı kalır). |
| `mono` | Siyah-Beyaz / Sepya | Griye çevirir; sepya artınca sıcak kahverengi tona boyar. |
| `invert` | Negatif | Renkleri tersine çevirir (negatif flaş). |
| `blockglitch` | Blok Glitch | Yatay şeritler rastgele yana kayar, kırmızı/mavi kanallar ayrışır. |
| `scanline` | Tarama Çizgileri | Eski CRT ekran gibi ince yatay koyu çizgiler ekler. |
| `wave` | Dalga | Satırları sin dalgasıyla yana kaydırıp görüntüyü sudaymış gibi dalgalandırır. |
| `vignette` | Vinyet | Kenar ve köşeleri karartıp bakışı merkeze toplar. |
| `pixelate` | Pikselleştir | Görüntüyü büyük kare bloklara indirger. |
| `filmgrain` | Film Greni | Her karede değişen ince film tanesi gürültüsü ekler. |
| `letterbox` | Sinema Bandı | Üst ve alta bant çekerek geniş perde sinema oranı verir. |
| `lightleak` | Işık Sızıntısı | (screen) Kenarlardan sızan, yavaşça kayan sıcak turuncu-sarı ışık lekeleri ekler. |
| `shockring` | Şok Halkası | (add) Bir noktadan dışa doğru büyüyüp sönen parlak ışık halkası çizer. |
| `speedlines` | Hız Çizgileri | (add) Merkezden kenarlara titreşen ince beyaz radyal çizgiler ekler. |
| `sparks` | Kıvılcımlar | (add) Bir noktadan saçılan kıvılcım, konfeti, yıldız, kar ya da kor ekler (Çeşit, Adet 8–64, Yayılma/Yön; bkz. §13). |
| `rotshake` | Dönme Sarsıntısı | Görüntü merkezinin etrafında hızla sağa sola döner gibi sallanır; yumruk ve çarpma anları için. |
| `bounce` | Kamera Sekmesi | Görüntü yaya bağlıymış gibi yukarı aşağı sekip durulur; iniş ve düşme anları için. |
| `squash` | Ezilme-Uzama | Görüntü yana genişlerken boyu kısalır (ya da tersi), sonra lastik gibi sekerek düzelir; çizgi film vuruşları için. |
| `zoomblur` | Zoom Bulanıklığı | Görüntü merkezden dışa doğru çizgiler halinde bulanıklaşır, hızla ileri atılmış hissi verir; hız ve vuruş anları için. |
| `wiggle` | El Kamerası | Görüntü elde tutulan bir kamera gibi yavaşça ve düzensizce kayıp hafifçe yatar; belgesel ve gerilim sahneleri için. |
| `ripple` | Su Halkası | Suya taş atılmış gibi merkezden dışa yayılan halkalar görüntüyü dalgalandırır; düşüş, büyü ve geçiş anları için. |
| `swirl` | Girdap | Görüntünün ortası lavabo suyu gibi kendi etrafında burkulur; hipnoz, baş dönmesi ve geçişler için. |
| `bulge` | Şişirme / Sıkıştırma | Görüntünün ortası büyüteç altındaymış gibi şişer ya da içe doğru büzülür; komik vurgu ve şaşkınlık anları için. |
| `fisheye` | Balık Gözü | Görüntü geniş açılı bir mercekten bakılmış gibi kenarlara doğru bükülür; kaykay videosu ve komik yakın çekimler için. |
| `heathaze` | Sıcak Hava | Görüntü asfalt üstündeki sıcak hava gibi ince ince titreşip yukarı doğru akar; çöl, ateş ve serap sahneleri için. |
| `mirror` | Ayna | Görüntünün bir yarısı aynadaymış gibi öbür yarıya yansır; simetrik, kaleydoskop benzeri kareler için. |
| `motionblur` | Yön Bulanıklığı | Görüntü seçilen yönde hızla kaymış gibi çizgisel olarak bulanıklaşır; savrulma, hızlı kaydırma ve geçişler için. |
| `strobe` | Stroboskop | Görüntü saniyede belirli sayıda yanıp söner; parti ışığı ve ritmik vuruş anları için. |
| `tint` | Sıcaklık / Renk Tonu | Görüntüyü sıcak (turuncu) ya da soğuk (mavi) yapar, isteğe bağlı yeşil/mor ton ekler; beyaz dengesi ayarı gibi. |
| `duotone` | İki Ton | Görüntüyü yalnız iki renkle boyar: koyular birinci renge, açıklar ikinci renge döner; afiş ve klip havası verir. |
| `posterize` | Posterleştir | Her renk kanalını birkaç sabit basamağa indirir; yumuşak geçişler düz renk bantlarına döner, afiş baskısı gibi görünür. |
| `threshold` | Eşik | Görüntüyü yalnız siyah ve beyaza ayırır: eşikten açık yerler beyaz, koyu yerler siyah olur; fotokopi ve gölge oyunu görünümü. |
| `vhs` | VHS | Eski video kaset görüntüsü: satırlar hafifçe yana titrer, renkler kenarlara taşar, gren ve alt kenarda bozuk bir bant belirir. |
| `crt` | CRT Ekran | Görüntüyü eski tüplü televizyonda gösterir: kenarlar bombeli bükülür, yatay tarama çizgileri ve RGB nokta maskesi belirir, köşeler kararır. |
| `digitalnoise` | Dijital Parazit | Görüntüde rastgele kare bloklar her karede rengârenk parazitle dolar; bozuk dijital yayın ve veri hatası görünümü. |
| `halftone` | Yarım Ton | Görüntüyü gazete baskısı gibi beyaz kâğıt üzerinde siyah noktalarla çizer; koyu yerlerde noktalar büyür, açık yerlerde küçülür. |
| `sketch` | Kara Kalem | Görüntüyü kâğıt üzerine kara kalemle çizilmiş gibi gösterir: yalnız nesnelerin kenarları koyu çizgi olarak kalır. |
| `emboss` | Kabartma | Görüntüyü gri bir yüzeye kabartılmış gibi gösterir: kenarların bir yanı aydınlanır, öbür yanı gölgede kalır. |
| `dither` | Titreşimli Renk (Bayer) | Renkleri birkaç basamağa indirir ama geçişleri düzenli bir nokta deseniyle taklit eder; eski oyun konsolu ve GIF görünümü. |
| `glow` | Parıltı (Bloom) | **Çok geçişli (§14).** Karenin en parlak yerlerinden yumuşak, geniş bir ışıma yayar; eşik, yarıçap, şiddet, ışık rengi, geniş hale payı; "Büyük alanları koru" (0 = klasik; büyüdükçe beyaz gökyüzü/duvar gibi geniş yüzeylerin ışıması kısılır, lamba gibi küçük kaynaklar parlar); 4 stil. |
| `lightrays` | Işık huzmesi | **Çok geçişli (§14).** Parlak yerlerden, seçilen merkezden dışa doğru uzanan ışık huzmeleri (god rays); merkez önizlemede sürüklenir; 4 stil. |
| `gaussblur` | Bulanıklık (kaliteli) | **Çok geçişli (§14).** Pürüzsüz Gauss bulanıklığı, yarıçap 0–80 px; 0 = kare aynen; 4 stil. |
| `chromaradial` | Işınsal Renk Kayması | Kırmızı/mavi kanalı merkezden dışa farklı ölçekte okur: merkez temiz, kenarlarda gökkuşağı saçak (lens kusuru). ≈ 38 ms |
| `displace` | Bükme (gürültü) | **Çok geçişli.** Tohumlu, akan değer gürültüsüyle pikselleri kaydırır: sıcak hava, su altı, rüya. ≈ 43 ms |
| `kaleido` | Kaleydoskop | Kareyi 3–16 pasta dilimine böler, dilimleri aynalar; döndükçe simetrik desen. ≈ 62 ms |
| `tunnel` | Tünel | Kutupsal koordinatla kareyi tünel duvarına sarar; görüntü merkezden dışa akar, ortası sisli. ≈ 62 ms |
| `hexmosaic` | Altıgen Mozaik | Petek altıgen hücrelerin merkez rengini hücreye yayar; isteğe bağlı çizgi. ≈ 58 ms |
| `oldfilm` | Eski Film | **Çok geçişli.** Sepya, dikey çizikler, kare başına değişen toz, titreyen parlaklık, vinyet. ≈ 68 ms |
| `edges` | Kenar Çizimi | **Çok geçişli.** Sobel tarzı kenar bulma; neon çizgi ya da çizgi film konturu. ≈ 57 ms |
| `thermal` | Termal Kamera | Parlaklığı mavi-mor-kırmızı-sarı-beyaz sıcaklık rampasına çevirir (4 skala). ≈ 38 ms |
| `riso` | Risograf | **Çok geçişli.** İki mürekkep rengi, kayık hizalama, kâğıt greni. ≈ 60 ms |
| `tiltshift` | Minyatür (tilt-shift) | **Çok geçişli.** Odak bandı dışında 1/8 dokuda bulanıklık + doygunluk: maket görünümü. ≈ 47 ms |
| `radialburst` | Radyal Patlama | (Darbe · G69) **Çok geçişli** (yarı boyutta ışın haritası). Merkezden fırlayan 8–64 dilim: Çizgi · Dolu dilim · Halftone (nokta deseni); tohumlu boy/parlaklık, zarfla uzar; Güç 1–2 daha uzun ve kalın; `normal` karışım (siyah manga çizgisi de olur). ≈ 41 ms |
| `sharpen` | Keskinleştir | **Çok geçişli.** Unsharp mask (4 komşu ortalaması, yarı dokuda); halka sınırlı. ≈ 46 ms |
| `rain` | Yağmur | **Çok geçişli**, (screen) Eğik düşen yakın/uzak yağmur çizgileri (sütun hash'i). ≈ 56 ms |
| `ledscreen` | LED Ekran | Hücre başına yuvarlak/kare/RGB şeritli LED, aralar siyah. ≈ 36 ms |
| `glitchslice` | Kayan Dilim Glitch | İnce yatay dilimler tohumla sağa/sola fırlar, RGB ayrılır; kısa darbe. ≈ 80 ms |
| `colorkey` | Renk Anahtarı (Arka Planı Kaldır) | (G63) Seçilen zemin rengini (yeşil/mavi perde, siyah, beyaz…) SAYDAM yapar; altındaki katman görünür. **Yalnız klibe eklenir** (§16). Tolerans, kenar yumuşaklığı, taşma bastırma, Otomatik·Renk·Parlaklık ayırma, ters çevir, Sonuç·Maske·Önce görünümü. ≈ 43 ms |
| `sc_solarize` | Solarizasyon | (Renk · G52) Eşikten parlak yerler negatife döner, koyular aynen kalır. ≈ 23 ms |
| `sc_tritone` | Üç Ton | (Renk · G52) Gölge, orta ton ve ışık üç ayrı renge boyanır. ≈ 55 ms |
| `sc_vibrance` | Canlılık | (Renk · G52) Soluk renkler canlanır, zaten canlı olanlar az değişir; eksi değer soldurur. ≈ 22 ms |
| `sc_filmbaski` | Film Baskısı | (Renk · G52) **Çok geçişli.** 10 analog film görünümü, parlakların çevresinde kızıl halasyon, projektör titremesi. ≈ 87 ms |
| `sc_donmebulanik` | Dönme Bulanıklığı | (Bozulma · G52) **Çok geçişli.** Merkez etrafında yay biçiminde dönme bulanıklığı; merkez net. ≈ 59 ms |
| `sc_bokeh` | Bokeh (Mercek) Bulanıklığı | (Bozulma · G52) **Çok geçişli, ağır.** Parlak noktalar diyafram biçiminde (daire, altıgen, halka…) disklere açılır. ≈ 180 ms |
| `sc_kanalbulanik` | Kanal Bulanıklığı | (Bozulma · G52) **Çok geçişli.** Kırmızı/yeşil/mavi ayrı ayrı yumuşar: renkli saçaklar. ≈ 47 ms |
| `sc_kademelibulanik` | Kademeli Bulanıklık | (Bozulma · G52) **Çok geçişli.** Bir taraf net, seçilen yöne doğru bulanıklık artar. ≈ 87 ms |
| `sc_dagitma` | Dağınık Bulanıklık | (Bozulma · G52) **Çok geçişli.** Pikseller rastgele komşularla yer değiştirir: buzlu cam, kum. ≈ 72 ms |
| `sc_oluklucam` | Oluklu Cam | (Bozulma · G52) **Çok geçişli.** Silindir cam çubukların arkasından bakar gibi bükme, renk saçağı, parlama. ≈ 81 ms |
| `sc_camkaro` | Cam Karolar | (Bozulma · G52) Her karenin içinde büyüteç gibi bükülen cam karo duvar. ≈ 53 ms |
| `sc_kurelestir` | Küreleştir | (Bozulma · G52) Ortaya cam küre: bombeli görüntü, kenar ışığı, dışı karartılır. ≈ 71 ms |
| `sc_cubukkayma` | Çubuk Kaydırma | (Bozulma · G52) Paralel çubuklar kendi doğrultularında farklı miktarda kayar. ≈ 82 ms |
| `sc_egme` | Eğme (Kavisli Ekran) | (Bozulma · G52) Karenin uçları gerçek perspektifle size doğru ya da arkaya kıvrılır. ≈ 82 ms |
| `sc_halkadondur` | Halka Döndürme | (Bozulma · G52) **Çok geçişli.** Eş merkezli halkalar farklı açılarda döner. ≈ 83 ms |
| `sc_kutupsal` | Kutupsal Koordinat | (Bozulma · G52) Kareyi daireye sarar ya da daireyi düz şeride açar (küçük gezegen). ≈ 61 ms |
| `sc_uzatma` | Piksel Uzatma | (Bozulma · G52) Bir noktadan seçilen yöne görüntü çizgiler halinde uzar. ≈ 54 ms |
| `sc_perspektif` | 3B Perspektif | (Bozulma · G52) Görüntü levha gibi sağa-sola, öne-arkaya döner. ≈ 91 ms |
| `sc_kosesabit` | Köşe Sabitleme | (Bozulma · G52) Dört köşe istenen noktalara çekilir (tabelaya/ekrana oturtma); 4 tutamak. ≈ 94 ms |
| `sc_ascii` | ASCII Sanatı | (Stil · G52) **Çok geçişli.** Görüntü işaretlerle (#, @, %, … ya da blok/01) siyah zemine çizilir. ≈ 69 ms |
| `sc_karatahta` | Kara Tahta | (Stil · G52) **Çok geçişli.** Tebeşir kenar çizgileri, çapraz tarama ve toz. ≈ 86 ms |
| `sc_sikistirma` | Sıkıştırma Bozulması | (Stil · G52) **Çok geçişli.** JPEG blokları, bantlaşan tonlar, renk sızması. ≈ 66 ms |
| `sc_konturlar` | Kontur Çizgileri | (Stil · G52) Parlaklık harita yükselti eğrilerine döner. ≈ 86 ms |
| `sc_gravur` | Gravür | (Stil · G52) **Çok geçişli.** Banknot gibi kazıma çizgileri: tek, çapraz ya da sarmal. ≈ 64 ms |
| `sc_kagit` | Kâğıt Dokusu | (Stil · G52) **Çok geçişli.** Lifli, pütürlü kâğıda basılmış görünüm. ≈ 67 ms |
| `sc_isilti` | Işıltı (Bling) | (Işık · G52) **Çok geçişli.** Parlak yerlerde göz kırpan dört kollu yıldızlar. ≈ 81 ms |
| `sc_kabartmadoku` | Kabartma Dokusu | (Stil · G52) **Çok geçişli.** Mermer taş ya da yün kumaş kabartısı üstüne basılmış görüntü. ≈ 90 ms |
| `sc_suluboya` | Sulu Boya | (Stil · G52) **Çok geçişli.** Kuwahara süzgeciyle boya lekeleri, kâğıt tanesi, akıntı. ≈ 73 ms |
| `sc_yansima` | Yansıma Zemini | (Stil · G52) **Çok geçişli.** Karenin altı, uzaklaştıkça bulanıklaşıp sönen aynalı zemin olur. ≈ 68 ms |

**Shaders.com'dan taşınan geçişler (G52, `BuiltIn\Transitions\`, biçim §15):**

| code | Ad | Ne yapar |
|---|---|---|
| `sc_kapi` | Ahır Kapısı | (Geçiş) Ortadan iki kanat açılır ya da iki yandan kapanır. ≈ 47 ms |
| `sc_jaluzi` | Jaluzi | (Geçiş) Paralel şeritler aynı anda kapanır. ≈ 45 ms |
| `sc_dilim` | Dilim Kaydırma | (Geçiş) Şeritler zıt yönlere kayıp gider. ≈ 71 ms |
| `sc_saat` | Saat İbresi | (Geçiş) Dönen ibre eski klibi süpürür. ≈ 48 ms |
| `sc_halka` | Halka Dalga | (Geçiş) Merkezden dışa halkalar sırayla değişir. ≈ 37 ms |
| `sc_elmas` | Elmas Silme | (Geçiş) Izgarada büyüyen baklavalar. ≈ 30 ms |
| `sc_dama` | Dama Silme | (Geçiş) Dama kareleri iki dalgada silinir. ≈ 43 ms |
| `sc_blok` | Blok Erime | (Geçiş) Bloklar rastgele sırayla dağılır. ≈ 58 ms |
| `sc_cubuk` | Rastgele Çubuklar | (Geçiş) Çubuklar rastgele sırayla kaybolur. ≈ 75 ms |
| `sc_gurultu` | Gürültülü Erime | (Geçiş) Organik lekeler büyüyerek yeni klibi açar. ≈ 77 ms |
| `sc_sayfa` | Sayfa Kıvırma | (Geçiş) Sayfa köşeden kıvrılıp kalkar, gölge ve parlama. ≈ 87 ms |

Süreler 1080p, CPU, tek kare (G52 worker ölçümü). Kaynak ve lisans: `docs\LISANSLAR.md` "shaders.com".

## 12. Işık efektleri (G41: lineer toplama, yumuşak tavan, sıcaklık rampası, iki genişlikli hale) ve GPU/CPU tutarlılığı

Işık veren efektler (`flash`, `lightleak`, `shockring`, `sparks`, `strobe`) aynı dört adımı izler. Yeni bir ışık efekti yazarken de böyle yaz:

1. **Şiddeti lineer topla.** Işıklar gerçek dünyada toplanır; ekrandaki 0–1 sayılar ise "gamma kodlu"dur. `g = g1 + g2 + …` şiddetleri toplar,
   renk karışımı ise `LinearBlend` (add/screen) ya da `sonuç² = kare² …` + `sqrt` ile lineer uzayda yapılır. *Gözle:* iki ışık üst üste geldiğinde
   orta tonlar patlamaz, kesişim yumuşakça parlar.
2. **Yumuşak tavan:** `u = g / (1 + 0.5·g)` (`lightCeil`). Küçük `g`'de neredeyse `g`'nin kendisi; büyüdükçe yavaşça 2'ye doyar.
   *Gözle:* parlak yerler "düz beyaz"a patlamaz, kademeli doyar. (Düz `min(g, 1)` kesmesi bir plato bırakır; bu bırakmaz.)
3. **Sıcaklık rampası (`heatRamp(u, tone)`):** gri değeri tek tonla çarpmak yerine her renk kanalı kendi hızıyla doyar:
   `renk = min(1, (ton² + 0.02) · 90·u⁴)`. *Gözle:* zayıf ışık koyu kırmızımsı, orta kısım ana ton (turuncu→sarı), **beyaz yalnız çekirdekte**
   (akkor/ateş gibi). `@color` parametresi rampanın ana tonunu kaydırır.
4. **Değer profili (`lightProfile`):** düz 1.0 yerine plato + omuz + **iki genişlikli hale**: `1/(1+(d/r1)⁴) + h/(1+(d/r2)²)` (r2 ≫ r1).
   *Gözle:* dar parlak bir çekirdek ve çevresinde geniş sönük bir ışıma.

Çıktıyı (`add`/`screen` efektlerinde) kodlu renk olarak döndür; motor lineer karışımı kendisi yapar. `normal` efektlerde (`flash`, `strobe`) karışımı
efektin içinde yap: `1 − (1−kare²)(1−ışık²)` sonra `sqrt`. `uEnv = 0` iken şiddet 0 → rampa 0 → sonuç kareye eşit kalmalı.

### Neden `hash12` / `sin` değil, `hashI12`?
Bir float'ın mantisi 24 bittir. `fract(sin(x) · 43758)` gibi ifadelerde GPU'nun `sin`'i CPU'nunkinden çok az farklıdır; büyük çarpan bu farkı büyütür ve `fract`
onu 0–1'e taşır: GPU ile CPU **tamamen farklı sayı** üretir (ölçüldü: 1080p'de 4 milyon kanal değerinden çoğu farklı). `hashI12` yalnız 2²⁴ = 16 777 216'nın altındaki
**tam sayılarla** çalışır (float bunları kayıpsız tutar) ve `mod` ile karıştırır; SkSL `uint` ve `^ << &` desteklemez, bu yüzden hash böyle kurulur.
GPU ve CPU'da bit eşit çıktığı RenderSandbox 28c'de 1080p'de sınanır. `hash12`/`noise2` eski efektlerin altın kareleri için DEĞİŞMEDEN kalır; yeni
efektte `hashI12` kullan (gürültü efektlerinin taşınması ayrı iş).

### CPU'da hız ve GPU'da doğruluk dersleri (ölçüldü)
- **Fonksiyon parametresine atama yapma** (`u = clamp(u, 0, 1);`): CPU hızlı yolu bozulur, 5–30 kat yavaşlar. Önce yerel kopya al (`float v = clamp(u, 0, 1);`).
- **Uniform'a bağlı hesaplar da her pikselde yeniden yapılır** (CPU'da hoist yok). Pahalı bir hash'i yalnız uniform'dan hesaplıyorsan bile pikselde ödersin; `if` içine al.
- **Çoğu pikselin dışında kaldığı bölgelerde `if` ile erken ele** (ör. `sparks` yalnız `[0.3·vmax·t, vmax·t]` halkasında hesaplar). Raster hattı bitişik piksel gruplarını tamamen atlar.
- **`inversesqrt` ve `atan` GPU'da CPU'dan farklı (daha az hassas) olabilir.** İnce çizgi gibi dik kenarlı şekilde fark büyür (ölçüldü: 54–96/255). `sqrt` tamdır; `atan` yerine
  küçük bir çok terimli (`sparks.sksl`) kullan.
- **Sıradan `if` bloğu CPU'da her zaman atlanmaz (T4-1'de ölçüldü):** koşul pikselden gelen bir değere (yerel değişken, fonksiyon
  sonucu) bakıyorsa, hiçbir piksel girmese bile blok içindeki `image.eval`'ler çalışır (10 ms yerine 110–155 ms). İki güvenli yol: koşulu
  doğrudan uniform'lardan yaz, ya da gövdeyi tek turluk döngüye al: `if (w > 0.0) for (int once = 0; once < 1; once++) { ... }`.
- **Piksel merkezine örnekle (K-039):** ızgara/hücre kullanan her hesapta hücre merkezini `(floor(p/b) + 0.5) * b` olarak al; piksel hücrenin tam kenarında
  durursa GPU ile CPU farklı hücreyi seçmesin.
- Dik rampa (`u⁴`) küçük konum hatasını büyütür; yeni rampa/profil yazarken GPU/CPU paritesini (RenderSandbox 28) mutlaka çalıştır.
- **Okuma ucuzluğu dokunun boyutuna bağlı (G102'de ölçüldü):** geçişle AYNI boyuttaki doku tek pikselden okunur, farklı boyuttaki 4 noktadan süzülür (birkaç kat pahalı).
  Yarı boyutta birkaç komşu okunacaksa önce kareyi yarı boya kopyalayan tek satırlık bir geçiş (`return image.eval(p);`) yaz, komşuları ondan oku (`look`'taki `small`).
- **Aritmetik de para tutar (G102):** tam boyda her üç kanallı çarpma/toplama ≈ 1–1,5 ms. `pow` yerine aynı biçimli çarpım (`x·(1 + b − b·x)`: siyah ve beyaz yerinde kalır), kare dışına
  taşan okumada `clamp` yazmama (dokular zaten kenara sabitli) ve Güç 1'de karıştırmayı atlama birlikte `look`'u %20 hızlandırdı.
- **Hız karşılaştırırken sürümleri DÖNÜŞÜMLÜ ölç:** makine yükü dakikadan dakikaya %50 oynatır. `G102_VARYANT=<klasör>` ile EffectsSandbox (`EFFECTSSANDBOX_ONLY=HIZ-G102`) klasördeki `look*.sksl` sürümlerini sırayla ölçer.

## 13. Çeşit, adet, tutamak, hızlı stil, zar (G57-A · biçim v3)

Eski efektler değişmeden çalışır; v3 yalnızca **ek** etiketler ve üst bilgi alanlarıdır. Hepsi `EffectDescriptor.Parse` ile doğrulanır; her hata Türkçe, geçerli değerleri ve
"bunu mu demek istediniz" önerisini içerir.

### 13.1 `@choice` — çeşit / seçim

```glsl
uniform float kind;   // @choice "Kıvılcım|Konfeti|Yıldız|Kar|Kor" @label "Çeşit" @default 0 @dice 0 4 @desc "Parçacığın türü."
```
- Değer **0'dan başlayan sıra**dır (Konfeti = 1). `@min`/`@max` yazma: 0 ve n−1 kendiliğinden atanır; yazarsan ve çelişirse hata. 2–16 seçenek; adlar eşsiz.
- Panelde ≤ 4 seçenek **sekme** (SegmentedTabs), daha fazlası **açılır liste**. Seçim parametreleri panelin en üstünde durur.
- Shader'da `if (kind < 0.5) {…} else if (kind < 1.5) {…}` diye ayır. **Hız:** koşul yalnız *uniform*'a bağlıysa (`kind`, `count`, …) Skia CPU yolu seçilmeyen dalı hiç çalıştırmaz;
  piksele bağlı bir `if` (ör. "halkanın içinde miyim?") işi atlatmaz, yalnız sonucu maskeler (bkz. `sparks.sksl` başındaki "HIZ DERSİ").
- **Keyframe:** seçim ve `@int` parametrelerinin ara değerleri **aşağı yuvarlanır** (`Floor(v + 1e-4)`; 2,7 → 2): anahtarlar arası geçiş `step` gibi basamaklıdır, "yarım çeşit" olmaz.
  Bu yuvarlama tek yerde yapılır (`EffectParam.Quantize`, `EffectChain` shader'a vermeden önce), böylece önizleme, dışa aktarma ve GPU aynı sonucu verir.
- Komutlarda seçim sayıyla ya da **seçenek adıyla** verilebilir: `setParam {"name":"kind","value":"Konfeti"}`.

### 13.2 `@int` — tamsayı (adet)

```glsl
uniform float count;  // @int @label "Adet" @min 8 @max 64 @default 48 @dice 16 64 @desc "Kaç parçacık (8–64)."
```
SkSL (ES2) döngü sınırının **sabit** olmasını ister: `for (int i = 0; i < n; i++)` içindeki `n` uniform olamaz. Adet kadar dönen bir efekt yazacaksan:
**sabit üst sınırla (`@max`) dön, `count`'tan sonrasında katkıyı kes**:

```glsl
float sum = 0.0;
for (int i = 0; i < 64; i++) {                 // sabit sınır = @max
    float on = (float(i) < count) ? 1.0 : 0.0;  // count'tan sonrası katkı vermez
    sum += on * parcacik(i);
}
```
Neden önemli: CPU'da döngü **her zaman 64 tur** döner (kesmek turu atlatmaz), yani **hız kapısı en büyük adette ölçülür** (1080p ≤ 100 ms, çok örnekli efektlerde ≤ 250 ms).
`sparks` döngüsüz kalır: pikselin açısı hangi dilimdeyse yalnız o dilimin parçacığını hesaplar (dilim sayısı = Adet), bu yüzden Adet 8 de olsa 64 de olsa maliyet aynıdır.

### 13.3 `@group advanced` ve `@dice`

- `@group advanced`: ana 2–5 ayar görünür kalır, kalanı "Gelişmiş ▸" altına iner (kapalı başlar; açık/kapalı tercihi efekt koduna göre oturum boyunca hatırlanır). Yalnız `advanced` geçerlidir.
- `@dice min max`: 🎲 Zar'ın bu parametre için kullanacağı **"güzel aralık"**. Zar `System.Random` kullanmaz: değer, **zar tohumu + parametre adı**ndan türeyen bir tamsayı karıştırıcıdan (`ParamDice`) gelir;
  aynı tohum → aynı değerler. Ondalık parametre 3 haneye yuvarlanır; `@int`/`@choice` en yakın tamsayıya. `@dice`'sız parametreye (ve renge) zar **dokunmaz**. Zar ayrıca efektin tohumunu (`uSeed`) yeniler.

### 13.4 Üst bilgide `handles` — ekranda tutulup sürüklenen noktalar

```json
"handles": [
  { "kind": "point",  "x": "cx", "y": "cy", "label": "Kaynak" },
  { "kind": "radius", "of": "cx,cy", "param": "rMax", "label": "Yarıçap" },
  { "kind": "angle",  "of": "cx,cy", "param": "dir",  "label": "Yön" }
]
```
| `kind` | Anlamı | Birim |
|---|---|---|
| `point` | tuvalde nokta; `x`, `y` = iki parametre | 0–1, sol üst (0,0), **y aşağı** |
| `radius` | `of` noktasından uzaklık = `param` | parametrenin kendi birimi (`@unit px` ise 1080p pikseli, yoksa kısa kenara oran) |
| `angle` | `of` noktasından yön = `param` | derece, 0 = sağ, **saat yönü** |

Tutamağın andığı parametreler var olmalı ve **sürekli** (ondalık) sayı olmalı: renk, seçim, tamsayı olamaz. Bilinmeyen tür: `bilinmeyen tutamak türü 'pont' — bunu mu demek istediniz: 'point'?`.
Tutamakları tuvalde çizen/sürükleyen arayüz G57-B'dir; bu tanım yalnız sözleşmedir (sürükleme sonucu `setParam` / `setKeyframe` komutudur).

### 13.5 Üst bilgide `styles` — hızlı stiller

```json
"styles": [
  { "name": "Altın yağmur", "params": { "kind": 2, "count": 32, "speed": 1.0, "color": "#FFD27A" }, "envelope": { "decayMs": 1000 } },
  { "name": "Kar yağışı",   "params": { "kind": "Kar", "count": 40 } }
]
```
- Stil = **adı olan parametre takımı** (+ isteğe bağlı kısmi zarf). Yazılmayan parametreler uygulanınca değişmez. Seçim parametresi sayıyla ya da seçenek adıyla yazılır.
- 3–6 stil önerilir (en çok 8). Adlar Türkçe ve eşsiz (büyük/küçük harf duyarsız). Aralık dışı değer, tanımsız parametre, kesirli tamsayı, bozuk renk/eğri → hata.
- Uygulamak: panelde kart tıklaması ya da `applyStyle {"id":"fx_3","style":"Altın yağmur"}` (tek geri al adımı; adı yanlışsa geçerli stiller + öneri).
- Zar: `randomizeParams {"id":"fx_3","seed":12}` (yalnız `@dice`'lı parametreler + `uSeed`; tohum verilmezse belgeden türetilir: her çağrıda farklı ama belirlenimli).
- `listEffects` / `vfxcli catalog` çıktısı bu alanları taşır: parametrede `choices`, `isInt`, `group`, `dice`; efektte `handles`, `styles`. `vfxcli describe` zincirdeki v3 özellikli efektlerin altına
  `sparks → seçim kind=[0=Kıvılcım|1=Konfeti|…] · tamsayı count=8..64 · gelişmiş: … · tutamak: … · stil: …` satırı ekler.

### 13.6 İlk parti

| Efekt | Yeni |
|---|---|
| `sparks` | Çeşit: Kıvılcım · Konfeti · Yıldız · Kar · Kor; Adet 8–64; Yayılma + Yön (huzme); Ömür; 5 stil. Hız düzeltmesi: bkz. `sparks.sksl` "HIZ DERSİ" |
| `lightleak` | Kaynak (Otomatik üst+sol = eski görünüm, bit bit aynı · Nokta), Yön, Leke sayısı 1–4, Hareket (Kay · Sabit · Nefes al). **Ağır ayar:** 3–4 leke (özellikle Nokta kaynağıyla) 1080p CPU'da 100 ms'i aşar; bilerek seçilen pahalı ayardır, sandbox kapısı 250 ms. Varsayılan (2 leke) 100 ms içindedir |
| `shockring` | Çeşit Tek (eski görünüm) · Çift · Dalgalı; merkez + yarıçap tutamağı |
| `flash` | Şekil Tam ekran (eski görünüm) · Işınsal · Yatay şerit; merkez noktası |
| `zoomblur` `swirl` `bulge` `ripple` `zoompunch` `squash` | Yalnız `handles` + 3 stil (gövde aynı) |
| `shake` `rgbsplit` `vhs` `colorgrade` `blockglitch` `vignette` | Yalnız `styles` + `@group advanced` + `@dice` (gövde aynı) |

## 14. Çok geçişli efektler (G58 · `// @pass`)

Bir efekt şimdiye kadar TEK shader'dı: `main`, karenin her pikseli için bir kez çalışır. Geniş ve yumuşak bir parıltı için ise yüzlerce komşu pikseli okumak gerekir;
CPU'da 1080p'de her `image.eval` ≈ 15 ms olduğundan bu imkânsızdır. Çözüm: efekti **birkaç küçük shader'a** böl. Ara sonuçlar KÜÇÜK dokulara (1/2, 1/4, 1/8 boyut) çizilir;
küçük dokuda aynı bulanıklık 4–64 kat az piksel işler; son geçiş tam çözünürlükte hepsini birleştirir. Efekt yine **TEK `.sksl` dosyasıdır**.

### 14.1 Biçim

```
/*{ "schemaVersion":1, "code":"glow", ..., "blend":"normal", ... }*/
// @pass bright scale=0.5                 ← 1. geçiş: yarı boyutlu doku
uniform shader image;                     ← her geçişte: efektin GİRDİ karesi
uniform float threshold;                  // @label "Eşik" @min 0 @max 1 @default 0.7 @desc "..."
half4 main(float2 p) { ... }              ← parlak kısmı ayır

// @pass blurH scale=0.25 in=bright       ← 2. geçiş: çeyrek boyut, 'bright'ı okur
uniform shader bright;                    ← önceki geçişin çıktısı, ADIYLA
uniform float radius;                     // @label "Yarıçap" @unit px @min 4 @max 120 @default 32 @desc "..."
half4 main(float2 p) { ... }

// @pass final in=blurH                   ← SON geçiş (scale verilmez = 1): efektin çıktısı
uniform shader image;
uniform shader blurH;
half4 main(float2 p) { ... }
```
- `// @pass` satırı yoksa dosya eskisi gibi tek geçiştir (eski yerleşik efektlerin hiçbiri değişmedi; çıktıları bayt bayt aynı).
- `// @pass ad [scale=…] [in=a,b,c]` — `ad` harfle başlar (harf/rakam/`_`), `image` olamaz, eşsiz olmalı. `scale` ∈ **1, 0.5, 0.25, 0.125** (her kenarda; verilmezse 1).
  Ara doku boyutu = ceil(genişlik × scale) × ceil(yükseklik × scale). `in=` en çok **3** ad; yalnız **ÖNCEKİ** geçişleri okuyabilir (döngü olmaz). En çok **8** geçiş.
- İlk `// @pass`'tan ÖNCEKİ kısım (üst bilgi, yorumlar, yardımcı fonksiyonlar) HER geçişe eklenir; orada `uniform shader` ve `main` olmaz.
- **SON bölüm efektin çıktısıdır** ve tam çözünürlükte olmalıdır (`scale` yazma). Zarf, `Mix` ve `blend` yalnız son geçişin çıktısına, tek geçişli efektteki gibi uygulanır.
- Her bölüm AYRI derlenir (başına `_prelude` eklenir). Hata satırı yine **dosyadaki satırdır** ve mesaj geçişi söyler: `Satır 42: [geçiş 'blurH'] unknown identifier 'x'`.
  Biçim hataları anlaşılırdır: bilinmeyen `in=` (önceki geçişlerin adları + "bunu mu demek istediniz"), ileri başvuru, yinelenen ad, geçersiz `scale` (geçerli değerler + öneri),
  8'den fazla geçiş, geçişin okuma listesinde olmayan `uniform shader`.
- **Kullanıcı parametreleri TEK listede toplanır.** Parametreyi ilk kullandığın geçişte tam tanımla (`// @label … @min … @default …`); öteki geçişlerde yalnız `uniform float radius;` yaz (işaretsiz).
  Başka bir geçişte tam tanımı tekrarlarsan AYNI olmalı; farklıysa hata ("FARKLI tanımlanmış"). Tür her geçişte aynı olmalı. Her geçişe yalnız KENDİ bildirdiği uniform'lar atanır.
- Standart uniform'lar (`uEnv`, `uIntensity`, `uSeed`, `uTime`, …) her geçişte kullanılabilir; kullanan geçiş bildirir.

### 14.2 Koordinat kuralı (tek cümle)
**Her geçişte `p`, O GEÇİŞİN KENDİ çıktı dokusunun pikselidir ve okuduğun her doku (`image` dahil) `p` ile okunur; ölçeği motor halleder.**
Yani `bright.eval(p)` her zaman "bu pikselin tam karşısındaki" noktadır; küçük dokuyu büyütürken motor doğrusal süzme (bilinear) kullanır, tam çözünürlükten küçüğe okurken 2×2 ortalama alır.
Bu geçişte `uResolution` o geçişin kendi boyutudur. İki ince nokta:
- `uScale` HER geçişte karenin `yükseklik/1080` oranıdır (`@unit px` parametreleri 1080p pikselidir ve zaten ×`uScale` gelir). Bir piksel uzunluğunu BU geçişin pikseline çevirmek için **`uPassScale` ile çarp**:
  `float st = radius * uPassScale;` (1/4 geçişte radius = 32 → 8 doku pikseli).
- Okuduğun doku BU geçişle aynı boyutta ise okuma en yakın pikseldir (bayt bayt aynı); farklıysa doğrusal.

### 14.3 Ne zaman çok geçişli yazılır, ne kadar tutar
Çok geçişli yazma nedenleri: (1) geniş bulanıklık/parıltı (küçük dokuda ucuz), (2) bir geçişin sonucunu ötekinin girdisi yapma (ayrılabilir Gauss: yatay sonra dikey = N yerine 2N örnek).
Maliyet pikseldir: bir geçişin süresi ≈ **piksel sayısı × `image.eval` sayısı** (CPU'da bir `image.eval` ≈ 7 ns/piksel).

| Geçiş boyutu | Piksel (1080p'de) | 9 örnekli geçiş (≈) |
|---|---|---|
| 1 (tam) | 2 073 600 | 135 ms |
| 0.5 | 518 400 | 34 ms |
| 0.25 | 129 600 | 8 ms |
| 0.125 | 32 400 | 2 ms |

Ölçülen (1080p, CPU, "paralel yükte": başka bir iş de koşuyordu; sınır = BM hedefi):

| Efekt | Geçiş | ms/kare | Hedef |
|---|---|---|---|
| `glow` varsayılan | 8 (1/8, 1/2, 1/4, 1/4, 1/8, 1/8, 1/4, tam; ilki yalnız "Büyük alanları koru" > 0 iken okur) | ≈ 53 | ≤ 60 |
| `glow` yarıçap 120 | 8 | ≈ 53 | ≤ 100 |
| `lightrays` varsayılan | 3 (1/2, 1/4, tam) | ≈ 68 | ≤ 80 |
| `gaussblur` 12 px | 6 | ≈ 60 | ≤ 60 |
| `gaussblur` 80 px | 6 | ≈ 61 | ≤ 100 |

Ara dokular efekt örneği başına bir kez ayrılır ve kareden kareye yeniden kullanılır; bir çıktı, onu okuyan SON geçişten sonra "ölür" ve dokusu sonraki geçişe verilir
(glow 1080p'de ≈ karenin %33'ü kadar bellek). Efektin zarfı 0 iken (`uEnv = 0`) ara geçişler **hiç çalışmaz**: kare aynen geçer.
`vfxcli check-effect` çok geçişli dosyayı da dener ve tüm geçişleri kapsayan ağırlık ölçümü verir.

### 14.4 Tam örnek (glow, kısaltılmış)
```
// @pass bright scale=0.5
uniform shader image;
uniform float threshold;  // @label "Eşik" @min 0 @max 1 @default 0.7 @desc "Yalnız beyaza yakın yerler parlar."
half4 main(float2 p) {
    half3 c = image.eval(p).rgb;
    float w = smoothstep(threshold - 0.1, threshold + 0.1, luma(c));   // eşiğin altı 0 (siyah), üstü 1
    return half4(c * half(w), 1.0);                                     // yalnız parlak yerler kalır
}

// @pass blurH scale=0.25 in=bright
uniform shader bright;
uniform float uPassScale;
uniform float radius;     // @label "Yarıçap" @unit px @min 4 @max 120 @default 32 @desc "Parıltının yayılma genişliği."
half4 main(float2 p) {
    float st = radius * 0.5 * uPassScale * 0.6;       // örnekler arası adım (bu dokunun pikseli)
    float2 d = float2(st, 0.0);                       // yatay; dikey geçiş float2(0, st)
    float3 s = float3(bright.eval(p).rgb) * 0.2408;                                                          // orta
    s += (float3(bright.eval(p + d).rgb) + float3(bright.eval(p - d).rgb)) * 0.2012;                         // ... her iki yana 4'er örnek (kısaltıldı)
    return half4(half3(s), 1.0);
}

// @pass final in=blurH
uniform shader image;
uniform shader blurH;
uniform float uEnv;
half4 main(float2 p) {
    float3 c = float3(image.eval(p).rgb);
    float3 g = float3(blurH.eval(p).rgb);
    g = g * g * uEnv;                                 // ışımayı lineere aç (kodlu²) ve zarfla çarp
    return half4(half3(sqrt(c * c + g)), 1.0);        // kareyi lineere aç, ışımayı ekle, geri kodla
}
```
Gerçek dosyalar: `MyProject.Effects\BuiltIn\glow.sksl`, `lightrays.sksl`, `gaussblur.sksl` (formüllerin gözle ne yaptığı yorumlarda).

### 14.5 Kavramlar (neden böyle?)
- **Bloom neden küçük dokuda yapılır?** Geniş yumuşak ışık yüzlerce komşu ister; 1/4 boyutlu dokuda 16 kat az piksel var, 1/8'de 64 kat. Sonuç zaten bulanık olduğundan küçük dokudan büyütmek gözle fark edilmez.
- **Ayrılabilir Gauss:** 2B Gauss çanı x ve y çanlarının çarpımıdır; önce yalnız yatay (N örnek), sonra yalnız dikey (N örnek) = 2N okuma. N² değil, SONUÇ AYNI.
- **Örnek adımı = 0.6–0.75 × sigma:** örnekleri sigma ile orantılı seyrek koymak ağırlıkları her yarıçapta aynı yapar; kaynak önceden yumuşatıldığından tarak izi oluşmaz (bu yüzden geniş hale ZATEN bulanık olan çıktıdan beslenir).
- **Neden lineer ışık?** Kodlu (gamma'lı) sayılar gerçek ışığın ≈ karekökü gibidir. Işıklar lineerde toplanır: kodluları doğrudan toplamak orta tonları patlatır. Bu motor kodlu² ile lineere açar, toplar, √ ile geri kodlar.

## 15. Geçiş yazma (G53 · `"kind": "transition"`)

Geçiş, efektin kardeşidir: **iki girdili** (çıkan klip `from`, giren klip `to`) ve tek bir ilerlemeyle (`uProgress`, 0 → 1) çalışan TEK `.sksl` dosyasıdır.
Efekt listesinde ve efekt kataloğunda görünmez; ayrı "geçişler" listesindedir (`TransitionLibrary`, sol panelde "Geçişler" sekmesi). Yerleşikler: `MyProject.Effects\BuiltIn\Transitions\<code>.sksl`.

### 15.1 Üst bilgi
```
/*{ "schemaVersion": 1, "code": "push", "name": "İtme", "category": "Geçiş", "description": "…",
   "kind": "transition", "durationMs": 500, "curve": "inOutCubic" }*/
```
- `kind: "transition"` zorunlu (yoksa dosya efekt sayılır, eski yol bayt bayt aynı). `durationMs` (50..10000, tamsayı ms) varsayılan süredir. `curve` (isteğe bağlı, varsayılan `inOutCubic`; §3'teki herhangi bir eğri adı ya da `cubic-bezier(...)`) ilerlemeye **motor** tarafından uygulanır.
- `blend`, `envelope` YAZILMAZ (geçiş çıktısı karenin yerine geçer; süreyi `durationMs` belirler). `handles` serbesttir (ör. `circle` merkez noktası).
- Çok geçişli `// @pass` bu sürümde geçişte **desteklenmez** (hata verir); geçiş tek shader'dır.

### 15.2 Shader
```glsl
uniform shader from;       // çıkan klibin karesi:  from.eval(p)
uniform shader to;         // giren klibin karesi:  to.eval(p)
uniform float2 uResolution;
uniform float uProgress;   // eğri uygulanmış ilerleme, 0 → 1
half4 main(float2 p) { return mix(from.eval(p), to.eval(p), half(uProgress)); }   // en yalın geçiş: çapraz solma
```
Standart uniform'lar (kullananı bildirir): `uResolution`, `uProgress`, `uTime` (geçişin başından sn), `uDuration` (sn), `uSeed` (geçiş kimliğinin numarası: `tr_3` → 3), `uFrame`, `uScale`. Kullanıcı parametreleri §5/§13 ile aynıdır (`@choice`, `@unit px`, `@color`…).
- **Sınır kuralı (seçimimiz):** ilerleme ≤ 0 → çıktı `from`'un, ≥ 1 → `to`'nun KOPYASIDIR; shader bu iki uçta hiç çalışmaz (bayt bayt aynılık shader'ın yuvarlamasına bağlı kalmaz). Shader yine de 0'a ve 1'e yakın değerlerde çıkan/giren klibe çok yakın görüntü vermelidir.
- Renkler gamma kodlu sayılarla karıştırılır (`fade` ortası kırmızı + mavi = (128, 0, 128)); lineer ışıkta karıştırmak istersen `sqrt(a*a*(1−t) + b*b*t)`.
- Hız: CPU'da `image.eval` koordinat değişince ≈ 20 ms/1080p; trigonometri ≈ 30–40 ms/çağrı, tamsayı hash'i (`hashI12`) pahalı. Çok örnekli geçişlerde (`spin`, `whip` = 6 örnek) 100 ms aşılır; sin/cos yerine seri açılım, hash yerine altın oran dizisi (`fract(x·0,7549 + y·0,5698)`) kullan.
- **C51 kesme dikişi kuralları** (whip/push/zoom): kesme anında (t = 0,5) hız en yüksek, iki klip AYNI yöne hareket eder; dikiş hareket bulanıklığının içinde kalır.

### 15.3 Modelde geçiş
İki **komşu** klip (çıkan klibin bittiği an = giren klibin başladığı an) arasındaki bağ: `{ "id":"tr_1", "transition":"push", "fromClip":"cl_2", "toClip":"cl_3", "durationMs":500, "params":{…}, "align":"center" }` (izin `transitions` dizisi).
- `align`: `center` (kesmenin iki yanına süre/2), `start` (kesmede başlar), `end` (kesmede biter).
- **Kaynak payı:** giren klibin başından ÖNCEKİ ve çıkan klibin sonundan SONRAKİ kareler kaynakta payı varsa gerçek kareler, yoksa ilk/son kare **dondurularak** kullanılır. Süre klip uzunluklarına sığmazsa (ör. giren klip 200 ms, center 1000 ms) pencere iki yanda **kısaltılır** (uyarı döner; belgedeki `durationMs` değişmez).
- Komutlar: `addTransition`, `setTransition`, `removeTransition`, `setTransitionAll` (izdeki her kesmeye; AMV). Klip taşınır/kırpılır/bölünür/silinir ve komşuluk bozulursa geçiş KALDIRILIR + uyarı döner; geri al geçişi de geri getirir.
- Ses: geçiş süresince iki klibin sesi **eşit güç** çapraz sönümlenir (çıkan cos, giren sin; ortada ikisi de −3,01 dB).

### 15.4 Yerleşik geçişler
`fade` Çapraz geçiş · `dipblack` Siyaha kararma · `dipwhite` Flaşla geçiş · `push` İtme · `slide` Kayarak örtme · `wipe` Silme · `circle` Daire açılma · `zoomin` Yakınlaşma · `zoomout` Uzaklaşma · `spin` Dönme · `whip` Savrulma · `glitch` Glitch · `paint` Boyayla belirme · `shatter` Cam kırılması (12 Voronoi parça).

**Pürüzsüz sürümler (K1; eskiler aynen durur):** `whip_smooth` Savrulma (pürüzsüz) · `zoom_smooth` Yakınlaşma (pürüzsüz, 2,5 kat) · `push_smooth` İtme (pürüzsüz). Üstel hızlan–hızlı dur, 12 örnek + piksel başına sabit sapma (hayalet kopya yok), kapatılabilir renk kayması, ayna kenar; CPU 1080p ≈ 220–260 ms (GPU'da akıcı).

**Işık süpürmesi (K1-2):** `lightsweep` — yumuşak kenarlı parlak bant kareyi süpürür (Yön Sağa · Sola · Aşağı · Yukarı, genişlik, eğim, güç, renk); kesme bandın ortasında gizlenir, bant dışında iki klip de aynen kalır, lineer 'screen' ışık; beyaza yakın alan ≤ karenin %25'i. CPU 1080p ≈ 55 ms.

## 16. Alfa üreten efekt (G63 · `colorkey` — arka planı kaldır)

Bütün efektler şimdiye kadar opak kare döndürdü (§7 kural 5). **Alfa üreten efekt** bir piksele "burası saydam" der; motor o pikselde klibin ALTINDAKİ katmanı gösterir.
`colorkey` bunun örneğidir: seçilen zemin rengini saydam yapar (yeşil perde, mavi perde, siyah fon, beyaz kâğıt). Kuralları:

1. **Premultiplied döndür:** `return half4(rgb * a, a);` — renk, alfa ile ÇARPILMIŞ olmalı (Skia böyle bekler). Düz renk + alfa (`half4(rgb, a)`) dönersen saydam kenarlarda koyu/açık hale çıkar.
   *Gözle:* `a = 0` → piksel tamamen yok (rgb de 0); `a = 1` → piksel olduğu gibi; arası yarı saydam.
2. **Yalnız KLİP efekti olarak çalışır.** Klibin efektleri klibin kendi karesine uygulanır, sonra klip tuvale bindirilir: saydam yer altındaki katmanı gösterir.
   Efekt İZİNE (tuvale) konursa tüm tuval saydam olur ve çıktı SİYAH çıkar — `vfxcli lint` bunu `COLORKEY_ON_TRACK` olarak yakalar. Arayüz ("Arka planı kaldır") hep klibe ekler.
3. **Karışım (Mix) 1 olmalı, blend `normal`:** motor `normal` blend + Mix = 1 efektin çıktısını `Src` ile yazar (alfa korunur). Mix < 1'de önce girdi opak çizilir, efekt üstüne bindirilir → alfa kaybolur, zemin kalır
   (`COLORKEY_MIX` uyarısı). Şiddeti Tolerans/Kenar yumuşaklığı ile ayarla, Mix ile değil.
4. **Zarf:** efekt klip boyunca tam güçte olmalı: üst bilgide `attackMs 0 · holdMs 60000 · decayMs 0`; klibe eklerken `addEffect {"effect":"colorkey","clip":"cl_1","startMs":0,"untilEnd":true}` (klip sonuna kadar sürer; 60 sn sınırı yoktur, klip uzatılınca/kırpılınca uyar).
   `uEnv = 0` (ya da `Güç` 0) iken alfa 1 kalır → kare bayt bayt aynıdır.
5. Altında hiçbir katman yoksa saydam alan tuval rengi (varsayılan siyah) olarak görünür (`COLORKEY_NOTHING_BELOW`, bilgi düzeyi).
6. **Hız dersi (G63-b):** CPU'da Skia, hiçbir pikselin girmediği bir `if { … }` BLOĞUNU atlar; ama erken `return` sonraki satırları **atlatmaz** (onlar yine hesaplanır, yalnız sonucu yok sayılır).
   Bu yüzden `colorkey` tek dönüşlü bloklar halinde yazılıdır: seçilmeyen ayırma modu, görünüm, taşma bastırma ve zaten saydam piksellerin renk işi hesaplanmaz.
   Sonuç eskisiyle bayt bayt aynı, 1080p'de ≈ 66 → ≈ 43 ms (zemini çoğunlukta olan yeşil perde karesi; karenin tamamı nesneyse ≈ 56 ms). Yeni efektte seçenekleri `if (…) { … } else { … }` bloklarıyla ayır.

### 16.1 `colorkey` nasıl ayırır? (YCbCr)
Renk iki parçaya bölünür: **Y** parlaklık (`0,2126·R + 0,7152·G + 0,0722·B`, Rec.709) ve **Cb, Cr** renk bilgisi (`(B−Y)/1,8556`, `(R−Y)/1,5748`; griler `0, 0`).
Piksel ile anahtar arasında renk uzaklığı `dC = |(Cb,Cr) − (Cbk,Crk)|` ve parlaklık uzaklığı `dY = |Y − Yk|` hesaplanır. **Siyahın ve beyazın "tonu" yoktur** (`Cb = Cr = 0`): onları yalnız parlaklık ayırır.
Bu yüzden `Ayırma = Otomatik`: anahtarın canlılığı `s = |(Cbk,Crk)| / 0,5` gri/siyah/beyaza yakınsa (`w = clamp(1 − 2s, 0, 1)`) parlaklığa, canlı renkse renge bakar: `d = mix(2·dC, dY, w)`.
Alfa: `a = smoothstep(Tolerans, Tolerans + Yumuşaklık, d)` — `d` toleransın altındaysa 0 (zemin), üstündeyse 1 (nesne).
**Taşma bastırma:** nesnenin kenarına zemin rengi karışır (yeşil ışıma). Anahtarın baskın kanalı (yeşil perdede G) kalan iki kanalın en büyüğünü aşamaz: `G = min(G, max(R, B))`; `Taşma bastırma` bu kısmayı ne kadar uygulayacağını söyler
(0 = hiç, 1 = tam). Gri/siyah/beyaz anahtarda ve **Ters çevir** açıkken uygulanmaz.

### 16.2 Anahtar rengi nereden gelir?
`keyColor` parametresi: renk kutusu · önizlemede **Damlalık** (tıklanan noktanın EFEKTSİZ karedeki rengi) · **Otomatik renk** (karenin kenar şeridinde — kısa kenarın %6'sı — en sık görülen renk; `vfxcli keycolor`, MCP `key_color`).
Kenarda baskın renk yoksa (kapsama < %35) tahmin uyarı taşır ("Kenarda baskın bir zemin rengi yok"); renk damlalıkla seçilir.
Komutla: `[{"command":"addEffect","as":"ck","args":{"effect":"colorkey","clip":"cl_2","startMs":0,"untilEnd":true}},{"command":"setParam","args":{"id":"$ck","name":"keyColor","value":"#00B140"}}]`

## 17. Üretici yazma (`kind: generator`)

Efekt bir görüntüyü **değiştirir**; **üretici** görüntüyü **sıfırdan çizer**. Girdi resmi yoktur: her piksel için renk yalnız pikselin konumundan (`p`), tuval boyutundan,
zamandan, tohumdan ve parametrelerden hesaplanır. Zaman çizgisinde sıradan bir klip gibi durur (taşı, kırp, dönüştür, maskele, karışım modu, klip efekti).

### Küçük örnek: iki renkli doğrusal gradyan
```
/*{
  "schemaVersion": 1,
  "kind": "generator",
  "code": "ikirenk",
  "name": "İki renk",
  "category": "Üretici",
  "description": "İki renk arasında düz (doğrusal) geçiş.",
  "blend": "normal"
}*/
uniform float2 uResolution;
uniform half3 colorA;     // @color @label "Sol renk" @default #1B1464
uniform half3 colorB;     // @color @label "Sağ renk" @default #F5576C
uniform float angleDeg;   // @label "Açı (°)" @min -180 @max 180 @default 0

half4 main(float2 p) {
    float2 q = p - 0.5 * uResolution;                       // merkeze göre konum (piksel)
    float a = radians(angleDeg);
    float2 d = float2(cos(a), sin(a));                       // geçişin yönünü gösteren ok
    float len = abs(d.x) * uResolution.x + abs(d.y) * uResolution.y;   // tuvalin o yöndeki boyu
    float t = clamp(dot(q, d) / len + 0.5, 0.0, 1.0);       // 0 = başlangıç kenarı, 1 = karşı kenar
    return half4(mix(colorA, colorB, half(t)), 1.0);        // üretici opak döner
}
```
**Gözle ne yapar:** `dot(q, d)` pikselin ok yönünde ne kadar ilerde olduğunu söyler; bunu tuvalin o yöndeki boyuna bölünce soldan sağa (açı 0) 0'dan 1'e artan bir sayı çıkar.
`mix` bu sayıya göre iki rengi karıştırır: solda tam Sol renk, ortada yarı yarıya, sağda tam Sağ renk. Açıyı 90 yapınca aynı geçiş yukarıdan aşağı akar.

### Kurallar
1. Üst bilgide `"kind": "generator"`; **`envelope` yazılmaz** (hata): üretici klip boyunca tam güçtedir. Giriş/çıkış için klibe opaklık keyframe'i ya da hazır animasyon ver.
2. **`image` okunmaz** (`image.eval` hata verir) ve `uniform shader image;` bildirmen gerekmez — motor tek geçişli üreticiye boş bir girdi kendisi ekler. Videoyu değiştirmek istiyorsan yazdığın şey efekttir.
3. Standart uniform'lardan işine yarayanları bildir: `uResolution`, `uTime` (klibin yerel zamanı, sn), `uSeed` (klibe özel tohum). `uEnv` hep 1'dir.
4. `uTime` ve `uSeed` dışında rastgelelik/zaman kaynağı yok: aynı tohum + zaman = bayt bayt aynı kare.
5. Konumlar 0–1, piksel boyutları `@unit px` (1080p referanslı): 540p önizleme ile 1080p çıktı aynı görünür. Ölçeği `uResolution`'a göre kur.
6. Alfa: dolu arka plan için `a = 1`. Işık katmanları (parlama, kutup ışığı) siyah zemin üstüne ışık çizip üst bilgide `"blend": "screen"` verir: siyah alttakini değiştirmez, ışık üstüne eklenir.
7. `@choice`, `@int`, `@color`, `handles`, `styles`, `@pass` (§13–14) efektlerdeki gibidir. Yumuşak (düşük ayrıntılı) görüntüleri `// @pass ... scale=0.25|0.5` ile küçük dokuda hesapla:
   CPU'da kapı 1080p'de 100 ms/kare; her gürültü örneği pahalıdır (§14.3).

Dosyayı denemek: `vfxcli check-effect ikirenk.sksl`, sonra `--effects-dir <klasör>` ile `vfxcli apply <proje> -` → `[{"command":"addGenerator","args":{"generator":"user/ikirenk"}}]`.
Yerleşik üreticiler `MyProject.Effects\BuiltIn\Generators\` klasöründedir (sıra: `BuiltInGenerators.cs`); her birinin başında formülün gözle ne yaptığı anlatılır.
