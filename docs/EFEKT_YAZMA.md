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
| `blend` | evet | `normal` (efekt kareyi değiştirir). `add` / `screen` ileride (siyah zeminde ışık üreten efektler) |
| `envelope` | evet | Varsayılan zarf: `attackMs`, `holdMs`, `decayMs` (tamsayı ms), `curve` |
| `source`, `license` | dış kaynaktan alındıysa | Ör. `"https://..."`, `"MIT"` |

- JSON içinde `*/` geçemez (yorumu kapatır).
- Zamanlar hep **tamsayı milisaniye**, alan adı birimiyle biter (`...Ms`).

### Zarf eğrileri (`curve`)

`A = attackMs, H = holdMs, D = decayMs`. Yükseliş hep `1 − (1−x)²` (hızlı başlar, vuruş hissi). Tepe 0 ms'de değil,
**33–67 ms'de** olmalı: gerçek darbelerde tepe 1–2 kare sonra gelir. Sönüş, `x` 0→1:

| `curve` | Formül | His |
|---|---|---|
| `exp` | `(e^(−ln100·x) − 0.01) / 0.99` | Hızlı düşer, uzun kuyruk — darbe, flaş |
| `linear` | `1 − x` | Düz, mekanik |
| `smooth` | `1 − x²(3 − 2x)` | Yumuşak başlar, yumuşak biter |
| `bounce` | `exp(x) · |cos(3πx)|` | Sönerken iki kez seker |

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
| `uEnv` | `float` | Zarf değeri 0–1 |
| `uIntensity` | `float` | Şiddet çarpanı (varsayılan 1) |
| `uSeed` | `float` | Bu efekt örneğinin tohumu |
| `uFrame` | `float` | Küresel kare numarası |
| `uScale` | `float` | `uResolution.y / 1080` |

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

Desteklenen tipler: `float` (kaydırıcı), `@color` ile `half3`/`float3`. Diğerleri (int, float2 …) şimdilik hata verir.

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

## 7. Kurallar (motor bunlara güvenir)

1. **Güç `uEnv * uIntensity` ile ölçeklenir.** `uEnv = 0` iken efekt görüntüyü değiştirmemeli.
2. **Belirlenimlilik:** rastgelelik yalnızca `hash12(... + uSeed)` ve her karede değişecekse `uFrame` ile. Aynı girdi + ayar + zaman = aynı çıktı.
3. **Çözünürlükten bağımsızlık:** piksel cinsinden parametreye `@unit px` koy; kodun içine gömülü piksel sabitlerini `uScale` ile çarp
   (`float block = 16.0 * uScale;`). Oransal konum için `float2 uv = p / uResolution;` (0–1, sol üst 0,0, **y aşağı**).
4. **Döngüler sabit sınırlı:** `for (int i = 0; i < 8; i++)`. Sınırı uniform olamaz.
5. Kareler opaktır; `half4` döndür ve alfayı 1 bırak (`c.a` girdiden gelir).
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

## 9. Hata mesajları

Derleme hatası satır numarası **senin dosyandaki satırdır** (üst bilgi dahil). Sık görülenler:
- `unknown identifier 'x'` — tanımsız değişken ya da bildirilmemiş uniform.
- `'pos' parametresinin tipi (float2) henüz desteklenmiyor` — §5'teki tiplerden birini kullan.
- Yardımcı fonksiyon adını (§6) yeniden tanımlamak hata verir.

## 10. LLM için kontrol listesi

- [ ] Dosya `/*{` ile başlıyor, JSON geçerli, `code` küçük harf ve eşsiz
- [ ] Her kullanıcı parametresinde `@label`, `@min`, `@max`, `@default`, `@desc`; pikseller `@unit px`
- [ ] Güç `uEnv * uIntensity` ile çarpılıyor; `uEnv = 0` → görüntü değişmiyor
- [ ] Rastgelelik yalnız `hash12`/`noise2` + `uSeed`/`uFrame`
- [ ] Döngüler sabit sınırlı, yardımcı adları yeniden tanımlanmamış
- [ ] Parametre adı SkSL yerleşik fonksiyonuyla çakışmıyor (ör. `degrees`, `radians`, `sin`, `step`, `mix` yasak: "symbol already defined" hatası verir)

## 11. Yerleşik efektler

`MyProject.Effects\BuiltIn\<code>.sksl` — örnek olarak okunabilir; her birinin başında formülün gözle ne yaptığı yazılıdır.

| code | Ad | Ne yapar |
|---|---|---|
| `shake` | Sarsıntı | Görüntüyü sönümlü bir titreşimle sarsar. |
| `flash` | Flaş | Ekranı bir anlığına flaş rengine boyar, hızla söner. |
| `rgbsplit` | RGB Kayma | Kırmızı/yeşil/mavi kanalları birbirinden ayırır (renkli kenar saçaklanması). |
| `zoompunch` | Zoom Vuruşu | Görüntü merkeze doğru bir anda yakınlaşıp geri çekilir. |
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
