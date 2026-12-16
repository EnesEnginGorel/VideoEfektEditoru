# GLSL / ShaderToy / ISF → SkSL dönüştürme

İnternetteki binlerce efekt GLSL ile yazılmıştır (ShaderToy, ISF, gl-transitions). Uygulamada **Shader editörü → "GLSL'den dönüştür…"**
düğmesi bir parça yapıştırmanı, bizim tek dosya `.sksl` biçimine (`docs\EFEKT_YAZMA.md`) çevirmeyi ve çeviremediği her yeri
**satır numarasıyla** söylemeyi sağlar. Hedef "yarı otomatik"tir: yaygın tek geçişli efektler derlenir olur, gerisi açık uyarıdır.

Kod: `MyProject.Effects\Glsl\GlslLexer.cs` (sözcük ayırıcı) + `GlslConverter.cs` (dönüştürücü); pencere: `MyProject.UI\Effects\GlslImportForm.cs`.
Komut satırından/kodla: `GlslConverter.Convert(metin, new GlslConvertOptions { Code = "neon", Source = "...", License = "MIT", Author = "..." })`.

## Nasıl çalışır (neden regex değil, sözcük ayırıcı)

Önce metin **jetonlara** ayrılır: boşluk, yorum, dizge, önişlemci satırı, sayı, tanımlayıcı, noktalama. Jetonlar art arda yazılınca girdi
bayt bayt geri çıkar. Dönüştürücü yalnız **kod olan tam sözcükleri** değiştirir:

| Girdi | Düz metin değiştirme (`vec2` → `float2`) | Sözcük ayırıcı |
|---|---|---|
| `vec2 uv;` | `float2 uv;` | `float2 uv;` |
| `vec2 myvec2;` | `float2 myfloat2;` (**bozuk**) | `float2 myvec2;` |
| `// vec2 burada yorum` | `// float2 burada yorum` | olduğu gibi |

## Neler otomatik çevrilir

| GLSL / ShaderToy / ISF | SkSL |
|---|---|
| `vec2/3/4`, `ivec*`, `bvec*`, `mat2/3/4` | `float2/3/4`, `int*`, `bool*`, `float2x2/3x3/4x4` |
| `mainImage(out vec4 fragColor, in vec2 fragCoord)` (ShaderToy) | `half4 effectMain(float2 p)`; `fragColor` yerel değişken, sonda `return half4(fragColor)` |
| `void main()` + `gl_FragColor` (ISF / düz GLSL) | aynı |
| `fragCoord`, `gl_FragCoord` | `float2(p.x, uResolution.y - p.y)` — ShaderToy'da **y yukarı**, bizde aşağı |
| `iResolution` | `float3(uResolution, 1.0)` (`.xy` çalışır) |
| `iTime`, `iGlobalTime`, ISF `TIME` | `uTime` |
| `iFrame`, ISF `FRAMEINDEX` | `int(uFrame)` |
| `texture(iChannel0, uv)`, `texture2D`, ISF `IMG_NORM_PIXEL(inputImage, uv)` | `sampleUv(uv)` = `image.eval(float2(uv.x, 1.0 - uv.y) * uResolution)` (y çevirmesi dahil) |
| ISF `IMG_PIXEL`, `IMG_THIS_PIXEL`, `texelFetch` | `samplePx(...)` / `image.eval(p)` (yaklaşık) |
| ISF `isf_FragNormCoord`, `RENDERSIZE` | `p / uResolution` (y çevrilmiş), `uResolution` |
| ISF `INPUTS`: `float`, `bool`, `long`, `color` | `uniform float/half3 ad; // @label … @min … @max … @default …` (parametre olur) |
| `#define AD 3.14159` | `const float AD = 3.14159;` (tamsayıysa `const int`) |
| `#define AD ifade` (nesne benzeri), `#define AD(x) ...` | metin olarak açılır (G78: gerçek önişlemci, aşağıya bak) |
| `#version`, `#extension`, `precision`, `lowp/mediump/highp` | silinir |
| `round`, `trunc`, `sinh`, `cosh`, `tanh` | dosyaya eklenen `*_sk` yardımcıları |
| girdide `p`, `image`, `hash12`, `uTime`… adı varsa | `_glsl` ekiyle yeniden adlandırılır (uyarılı) |

Üretilen dosyanın başı geçerli bir üst bilgidir: `code` (seçenek ya da `converted`), `name`, `category` (varsayılan "Genel"), `blend`
(varsayılan `normal`), varsayılan zarf (attack 30, hold 400, decay 300, smooth), `source`, `license` ve doluysa `author`.
Çevrilen shader'ın görüntüsünü `effectMain()` üretir; en alttaki `main()` onu **zarfla** sarar:

- `blend normal` → `mix(girdi, efekt, uEnv·uIntensity)`; zarf kapalıyken (`uEnv = 0`) kare **bayt bayt aynı** geçer.
- `blend add / screen` (ışık, overlay) → siyah zeminde ışık üretir; `uEnv = 0` → siyah → kare değişmez.
- `blend multiply` → `uEnv = 0` iken beyaz.

## Neler uyarıdır (otomatik çevrilemez)

Her uyarı: **girdinin satırı + makine kodu + Türkçe mesaj + ipucu**. Pencerede satıra tıklayınca soldaki kodda o satır seçilir.

| Kod | Ne zaman | Ne yapmalı |
|---|---|---|
| `IMOUSE` | `iMouse` kullanılmış — videoda fare yok, `float4(0.0)` verilir | Fareye bağlı kısmı sabit değer ya da parametreyle değiştir |
| `TEXELFETCH` | `texelFetch` — yaklaşık çevrilir | Önceki kareyi (Buffer) okuyan efekt tek geçişte çalışmaz |
| `CHANNEL_EXTRA` | ISF/GLSL: ek sampler2D; ShaderToy dışında iChannel1..3 — tek girdi (video karesi) var | Çok kanallı efekt yanlış görünebilir (ShaderToy iChannel1..3 artık gürültüye çevrilir: `TEXTURE_SUBSTITUTE`) |
| `MULTIPASS` | ISF çok geçişli (`PASSES`) / `PASSINDEX` | Tek geçişli sürüm ara |
| `LOOP_BOUND`, `WHILE_LOOP`, `WHILE_BOUNDED`, `LOOP_CONTINUE`, `LOOP_OUTER_VAR`, `LOOP_VAR_MODIFIED` | Döngü sınırı sabit değil / çevrilemeyen `while` / en çok 256 adıma sınırlandı / `continue` / dış sayaç kalıbı tanınmadı | Sabit üst sınırlı `for` yaz, içeride `break` (ayrıntı: G78 bölümü) |
| `MACRO_FUNCTION` | `##` birleştirmeli ya da değişken argümanlı `#define AD(x) …` (öteki makrolar artık otomatik açılır) | Gerçek fonksiyona çevir |
| `MACRO_EXPANDED`, `PREPROCESSOR` | `##` içeren nesne makrosu, `#include`, `#error`, eksik `#endif`, anlaşılmayan `#if` ifadesi | Elle çevir (basit `#define`/`#if` artık otomatik) |
| `GLOBAL_WRITE` | Global değişken fonksiyon içinde değiştiriliyor VE derleme başarısız | Yerel değişken ya da parametre yap (derleniyorsa uyarı verilmez) |
| `TEXTURE_SUBSTITUTE`, `CUBEMAP`, `FIXED_VALUE` | iChannel1..3 / 3B doku → kodla gürültü; küp doku (hata, çıktı yok); iDate/iSampleRate/iChannelTime sabit | Yukarıdaki G78 bölümü |
| `DERIVATIVE`, `UINT`, `INT_OP`, `ARRAY_CTOR`, `UNSUPPORTED_FUNC` | `dFdx/fwidth`, `uint`, `%` ve bit işleçleri, dizi kurucusu, `inverse/transpose`… | Mesajdaki ipucuna bak (`mod`, `hash12`, elle yazma) |
| `DISCARD` | `discard` | Girdi rengi döndüren `return` yapılır |
| `UNIFORM_UNKNOWN` | Bilinmeyen `uniform` | Sabite çevrilir; değeri yaz ya da parametre yap |
| `ISF_*` | Desteklenmeyen ISF girdi tipi / görüntü / JSON hatası | — |
| `SOURCE_UNKNOWN`, `LICENSE_UNKNOWN` | Kaynak ya da lisans boş | Doldur (aşağıya bak) |
| `NO_ENTRY` | `mainImage` / `main` bulunamadı | Tek geçişli bir parça yapıştır (ShaderToy "Image" sekmesi) |

Derleme hataları da aynı listede `DERLEME` koduyla, **girdinin** satırıyla görünür (`GlslConversionResult.SourceLineOf`).
Derlenmeyen sonuç da "Editöre aktar" ile editöre alınabilir: orada düzeltilir.

## G78 · Çevirici v2: bunlar artık OTOMATİK

ShaderToy shader'ları genellikle şu beş şeyle başlar; çevirici artık hepsini **kendisi** çevirir (satır numaraları değişmez, uyarılar yine girdinin satırını gösterir).

| Girdide | Çıktıda | Not |
|---|---|---|
| `#define AD değer`, `#define AD(a,b) gövde` (çok satırlı `\`, deyim makroları dahil), `#undef` | makro **metin olarak açılır** | Basit sayı sabiti (`#define N 40`, bir kez tanımlıysa) `const int N = 40;` kalır. İç içe makro ve özyineleme koruması var. |
| `#if / #ifdef / #ifndef / #elif / #else / #endif` (`defined(X)`, sayı karşılaştırması, `&& \|\| !`) | yalnız **seçilen kol** kalır | `GL_ES` tanımlı sayılır (ShaderToy WebGL'de öyle). Seçilmeyen kol hiç derlenmez. |
| `precision ...`, `#version`, `#extension` | silinir | |
| `while (koşul) gövde` | `for (int _w1 = 0; _w1 < SINIR; _w1++) { if (!(koşul)) break; gövde }` | SINIR: koşuldaki tamsayı sabiti (`i < 40`); yoksa 256 + `WHILE_BOUNDED` uyarısı |
| `do { } while (koşul);` | `for (…) { gövde; if (!(koşul)) break; }` | `continue` varsa `LOOP_CONTINUE` uyarısı |
| `int n; for (n = 0; n < 40; ++n) {…}` (sayaç döngünün DIŞINDA) | `{ n = 0; for (int _nI = 0; _nI < 40; _nI++) { n = _nI; … n = _nI + 1; } }` | `break`'te n = o anki indeks, normal bitişte n = 40 (orijinalle aynı). Kalıp tanınmazsa `LOOP_OUTER_VAR` uyarısı |
| `texture(iChannel1, uv)`, `textureLod`, `texelFetch(iChannelN…)`; `iChannel0`'ın **vec3** koordinatla okunması | `noiseTex2(uv)` / `noiseTex3(p)` | ShaderToy'un gürültü dokuları yerine **kodla gürültü**; `TEXTURE_SUBSTITUTE` uyarısı: görüntü orijinalden farklı olabilir |
| `iChannelResolution[i]` | `iChannelResolution_sk(i)` | kanal 0 = video karesi boyutu, ötekiler 256×256 |
| `iDate`, `iSampleRate`, `iChannelTime[i]` | `float4(0.0)`, `44100.0`, `0.0` + `FIXED_VALUE` uyarısı | belirlenimlilik için sabit |

Yeni yardımcılar `MyProject.Effects\BuiltIn\_prelude.sksl` içindedir (her efektin başına eklenir; kullanılmayan fonksiyon derlemede atılır):
`hash31(float3)`, `noise3(float3)` (3B değer gürültüsü), `noiseTex2(float2)` (256×256 tekrarlı, RGBA, ikili doğrusal), `noiseTex3(float3)` (32 tekrarlı 3B).
Hepsi **belirlenimlidir** (aynı girdi = aynı çıktı) ve çıktısı her kanalda [0,1]'dir.

**Önişlemci nedir?** Derleyici kodu görmeden önce metni kopyala-yapıştır mantığıyla değiştiren adımdır: `#define KARE(x) ((x)*(x))` dersen
`KARE(a+1)` → `((a+1)*(a+1))` olur; hesap yapılmaz, yalnız **metin** yerine konur. `#ifdef` hangi kolun koda gireceğini seçer.
SkSL'de önişlemci yoktur, bu yüzden çevirici onu kendisi çalıştırır (`MyProject.Effects\Glsl\GlslPreprocessor.cs`).

**Neden `while` yok?** Skia döngüleri **açar** (unroll): kaç adım döneceğini derleme anında bilmek ister. `while (x > 0.1)` ise çalışma anında biter.
Bu yüzden döngü sabit sınırlı `for` olur, koşul içeride `break` ile denetlenir (`GlslLoopRewriter.cs`).

### Ölçüm: fonksiyon içinde değiştirilen global değişken

`vec3 cam = vec3(0.0); void setup() { cam = …; }` türü kod Skia'da **derleniyor ve doğru çalışıyor** (G78 testinde ölçüldü) → çeviri dokunmaz, uyarı vermez.
Başka bir sebeple derleme başarısız olursa `GLOBAL_WRITE` uyarısı kalır ("yerel değişkene çevirip parametreyle geçirin").

### Anlaşılır hatalar

| Durum | Ne görürsünüz |
|---|---|
| Skia: `program is too large` | "Shader çok büyük: Skia döngüleri açıyor (adım sayısı × iç fonksiyonlar). Döngü sınırını (ör. MAX_ITER) düşürün, iç döngüleri ve gürültü katmanlarını azaltın; 3B ışın yürüyüşü (raymarching) sahneleri genelde efekt olarak çalışmaz — ayrı render edip video olarak ekleyin." Satır = en çok adımlı sabit `for` döngüsünün satırı |
| `uint` / bit işleçleri (`<< >> ^ & \|`) | `UINT` / `INT_OP`; adı `hash/murmur/pcg/scramble` olan `uint` fonksiyon varsa "bu bir hash fonksiyonu gibi görünüyor"; ipucu: `hash12(p)` / `hash31(p)` kullanın (sayılar aynı olmaz, rastgelelik aynı kalır) |
| `samplerCube` / `textureCube` | `CUBEMAP` hatası; **çıktı üretilmez** (yarım çeviri yok) |

### Çevrilemeyenler (bilerek)

- **Buffer A/B/C/D** (önceki kareyi okuyan, çok geçişli ShaderToy): tek geçişli efekt değildir.
- **Küp doku** (`samplerCube`), **ses / klavye / kamera / video** girdileri (`iChannel` ses ya da mikrofon).
- **`uint` hash'ler birebir**: bit işlemli Murmur / PCG aynı sayıları üretemez; `hash12` / `hash31` ile değiştirilir (rastgelelik aynı, sayılar farklı).
- **Çok büyük 3B sahneler** (raymarching, 100+ adım × iç içe gürültü): CPU'da 1080p kare başına saniyeler sürer; efekt olamaz. Ayrı render edip video olarak ekleyin.
- `##` (birleştirme) içeren makrolar, `#include`, değişken argümanlı makrolar (`MACRO_FUNCTION` / `PREPROCESSOR` uyarısı kalır).

### Lisans notu

**ShaderToy shader'larının varsayılan lisansı CC BY-NC-SA 3.0'dır: yazar başka lisans vermediyse ticari kullanılamaz.**
Üçüncü taraf ShaderToy kodu bu depoya girmez; çeviriciyi denemek için kendi küçük örneklerinizi kullanın (testler de böyle yazıldı).

## Önce / sonra

ShaderToy vinyet (girdi):

```glsl
void mainImage( out vec4 O, in vec2 U )
{
    vec2 uv = U / iResolution.xy;
    vec2 d = uv - 0.5;
    d.x *= iResolution.x / iResolution.y;   // en-boy oranı: daire, elips değil
    float v = smoothstep(0.85, 0.25, length(d));
    vec4 c = texture(iChannel0, uv);
    O = vec4(c.rgb * v, 1.0);
}
```

Çıktı (özet; üst bilgi ve sarmalayıcı kısaltıldı):

```glsl
float4 sampleUv(float2 uv) { return float4(image.eval(float2(uv.x, 1.0 - uv.y) * uResolution)); }

half4 effectMain(float2 p)
{
    float4 O = float4(0.0);
    float2 U = float2(p.x, uResolution.y - p.y);   // ShaderToy'da y YUKARI, bizde AŞAĞI: y'yi çevir
    float2 uv = U / float3(uResolution, 1.0).xy;
    float2 d = uv - 0.5;
    d.x *= float3(uResolution, 1.0).x / float3(uResolution, 1.0).y;
    float v = smoothstep(0.85, 0.25, length(d));
    float4 c = sampleUv(uv);
    O = float4(c.rgb * v, 1.0);
    return half4(O);
}
// ... + zarflı main(): k = uEnv·uIntensity; k = 0 → girdi aynen
```

## Lisans — neden önemli

Kod telifli bir eserdir; "internette açık" olması "istediğini alabilirsin" demek değildir.

- **ShaderToy'da lisans yazılmamışsa varsayılan CC BY-NC-SA 3.0'dır**: atıf zorunlu, **ticari kullanım yok**, türev iş aynı lisansla.
  Bu projeye (okul projesi olsa bile, ileride dağıtılabilir) bu lisanslı kod **alınmaz**; matematiği öğrenip kendi efektini yazabilirsin.
- **MIT** ve **CC0** serbesttir: MIT'te telif satırı ve lisans metni kalmalı (`docs\LISANSLAR.md`), CC0'da koşul yok.
- Dönüştürücüde `Source`, `License`, `Author` kutuları efektin üst bilgisine yazılır; boş bırakırsan `SOURCE_UNKNOWN` / `LICENSE_UNKNOWN` uyarısı çıkar.
- Gerçekten **lisansı dosyanın kendi yorumunda yazan** kaynaklar alınır; "bir yerde görmüştüm" yetmez.

## ShaderToy ilk partisi (`st_*` efektleri)

Öğrencinin topladığı arşivden (`C:\VFX_Referans\shadertoy`) **yalnız dosyasında açıkça MIT ya da CC0 yazanlar** dönüştürüldü; kütüphaneye giren
her `st_<ad>` efektinin üst bilgisinde `source`, `license`, `author` vardır. Liste, yazar/telif satırları ve MIT metinleri: `docs\LISANSLAR.md`
("ShaderToy ilk parti" bölümü). Girme koşulları: derleniyor, video üzerinde anlamlı (girdiyi işler ya da siyah zeminde ışık/overlay),
CPU 1080p ≤ 100 ms, `uEnv = 0` → çıktı = girdi, üst bilgi eksiksiz.
