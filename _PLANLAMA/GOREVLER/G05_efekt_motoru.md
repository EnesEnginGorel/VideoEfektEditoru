# G05 · Efekt motoru (`MyProject.Effects`) + 3 yerleşik efekt + EffectsSandbox

| Alan | Değer |
|---|---|
| Dalga | 1 (bağımsız) |
| Bağımlılık | — |
| Boyut | orta–büyük |
| Durum | 📝 prompt hazır (v2: K-017 — parametreler koddan, prelude, uSeed/uFrame, Mix) |

> **Öğrenciye:** `PROMPT` bölümündeki ``` içini yeni bir sohbette Sonnet'e yapıştır. Bitince bana "G05 bitti" de.
> G04 ile aynı anda yürütme (ikisi de .sln'ye proje ekler). G01 veya G02 ile aynı anda olabilir.
> Bu görev projenin kalbi; çıktısındaki `sheet.png`'ye mutlaka sen de bak.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (bunlar yeterli; C:\Proje\_PLANLAMA klasörünü OKUMA)
- Konum: C:\Proje — WinForms, .NET Framework 4.8, MyProject.sln (+ MyProject.slnx). Mevcut csproj'lar SDK tarzı (bir tanesine bak).
- C# 7.3 (record, switch ifadesi, "using var", nullable reference types YOK).
- Kaynak dosyalar UTF-8. Dosya okuma/yazma için editör araçlarını kullan; PowerShell Set-Content/Out-File ile kaynak yazma.
- Kod tanımlayıcıları İngilizce, yorumlar Türkçe. Öğrenci shader/VFX matematiğini öğreniyor: formüllerin GÖRSEL olarak
  ne yaptığını yorumlarda kısaca anlat.

## Görev
Video karelerine "matematiksel efekt" uygulayan motoru yaz. Her efekt = bir SkSL shader metni (Skia'nın GLSL benzeri dili)
+ küçük bir JSON üst bilgi (ad, kategori, zarf). Efekt başına ayrı C# sınıfı YAZILMAZ; motor geneldir.
Bu katman veritabanını ve ffmpeg'i BİLMEZ; girdi/çıktı SKBitmap veya ham BGRA bayt dizisidir.

Temel fikir "dalga × zarf": Zarf (envelope) efektin "ne zaman ve ne kadar güçlü" olduğunu söyleyen 0..1 eğridir;
motor C#'ta hesaplar ve shader'a uEnv olarak verir. Shader yalnızca uEnv ile çarpar, zamanı dert etmez.

Üç temel ilke:
1) PARAMETRELER KODDAN OKUNUR: kullanıcı parametresi, shader'daki bir uniform satırı + yanındaki yorum işaretleridir.
   Kod ile arayüz asla ayrışmaz; kaydırıcılar bu işaretlerden otomatik oluşacak (UI sonraki görev).
2) BELİRLENİMLİLİK: aynı girdi + aynı ayar + aynı zaman = bayt bayt aynı çıktı. Rastgelelik yalnızca hash(konum, uFrame, uSeed);
   System.Random YASAK. Önizleme ile dışa aktarma bu sayede birebir aynı olur.
3) Her şey metin/veri: ileride yapay zekâ araçları da efekt yazıp okuyabilecek; açıklama (desc/description) alanlarını doldur.

## Oluşturulacak proje: C:\Proje\MyProject.Effects\MyProject.Effects.csproj
- net48 class library, SDK tarzı. NuGet: SkiaSharp 3.116.1, Newtonsoft.Json 13.0.3. Proje referansı YOK.
- BuiltIn\* gömülü kaynak (<EmbeddedResource Include="BuiltIn\**\*" />).
- dotnet sln MyProject.sln add ... ve dotnet sln MyProject.slnx add ... ile iki çözüme de ekle.

### Standart uniform'lar (motor verir; isimler SABİT; kullanıcı parametresi DEĞİLDİR)
  image        shader   girdi kare (önceki efektin çıktısı); image.eval(p), p PİKSEL koordinatı
  uResolution  float2   kare boyutu (px)
  uTime        float    efektin YEREL zamanı (sn), efekt başlayınca 0
  uDuration    float    efektin toplam süresi (sn) = zarf toplamı
  uProgress    float    uTime / uDuration (0..1)
  uEnv         float    zarf değeri 0..1
  uIntensity   float    şiddet çarpanı (varsayılan 1)
  uSeed        float    efekt örneğinin tohumu (rastgelelik için; aynı tohum = aynı desen)
  uFrame       float    küresel kare numarası = floor(zaman_sn * Fps + 0.5) (her karede değişen gren/glitch için)
Kural: "u" + büyük harfle başlayan uniform'lar ve "shader" tipindekiler standarttır; geri kalan uniform'lar KULLANICI PARAMETRESİDİR.
KRİTİK: Skia, shader'da declare edilmemiş bir uniform'u builder'a vermeye izin vermez. Yalnızca SKRuntimeEffect.Uniforms
(string isim listesi) içindeki isimleri ata. (Başmühendis doğruladı: SkiaSharp 3.116.1'de Uniforms/Children isim listesi döner;
derleyici kullanılmayan uniform'ları da listede tutar.)

### Parametre işaretleri (uniform satırının sonundaki // yorumunda)
  uniform float amplitude;  // @label "Genlik (px)" @min 0 @max 80 @default 12 @desc "Tepe anındaki en büyük kayma."
  uniform half3 color;      // @color @label "Renk" @default #FFF2C0 @desc "Flaşın rengi."
- float → Type "float" (kaydırıcı). @min yoksa 0, @max yoksa 1, @default yoksa @min, @label yoksa uniform adı.
- half3 veya float3 + @color → Type "color" (renk seçici). @default "#RRGGBB" (yoksa #FFFFFF). Shader'a 0..1 aralığında
  new float[] { r, g, b } olarak verilir (başmühendis doğruladı: builder.Uniforms["color"] = new float[]{...} çalışıyor).
- Diğer tipler (int, float2, @color'sız half3…) → parametre olarak DESTEKLENMEZ: ShaderParamParser anlaşılır Türkçe hata döndürür
  ("'pos' parametresinin tipi (float2) henüz desteklenmiyor. Desteklenen: float, half3/float3 + @color").
- Sayılar CultureInfo.InvariantCulture ile ayrıştırılır (Türkçe Windows'ta ondalık virgül tuzağı!). Tırnaklı metinler "..." içinde.
- Ayrıştırma basit regex/satır tarama yeterli: her satırda ^\s*uniform\s+(\w+)\s+(\w+)\s*;\s*(//(.*))?$ ve yorumdaki @etiketler.

### Hazır yardımcılar (prelude)
- BuiltIn\_prelude.sksl dosyası (metni aşağıda) motor tarafından HER efektin kodunun BAŞINA eklenerek derlenir;
  kullanıcı hash12, noise2, rotate2, sdCircle, sdRing, sdBox, luma fonksiyonlarını tanımlamadan kullanabilir.
- Derleme hatası satır numarası düzeltmesi: Skia hatası "error: 34: unknown identifier 'x'" biçimindedir. Satır numarasından
  prelude'un satır sayısını ÇIKAR (prelude 31 satırsa 34 → 3) ki hata kullanıcının kendi kodundaki satırı göstersin.
  Satır prelude'un içine düşerse (≤ 0) "yardımcı kütüphanede" diye belirt. Düzeltilmiş hatalar CompileResult.Errors listesinde:
  CompileError { int Line; string Message } + ham metin CompileResult.RawError.
- Kullanıcı kodu prelude'daki bir ismi yeniden tanımlarsa Skia hata verir; bu beklenen davranış.

### Üst bilgi JSON biçimi (BuiltIn\<code>.json) — parametreler BURADA YOK, shader'dan okunur
{ "code": "shake", "name": "Sarsıntı", "category": "Darbe", "blend": "normal",
  "description": "Görüntüyü sönümlü bir titreşimle sarsar; darbe ve patlama anları için.",
  "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" } }
- blend şimdilik yalnızca "normal" (ileride "add"/"screen"; bilinmeyen değerde hata).

### Preset değerleri JSON biçimi (veritabanında saklanacak; bu katman yalnızca ayrıştırır/üretir)
{ "params": { "amplitude": 20, "color": "#FFE0A0" },
  "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 500, "curve": "exp" } }
- Eksik parametre → default. Fazlası → yok sayılır. float değerler min..max'a sıkıştırılır; renk geçersizse default.
- envelope yoksa üst bilginin zarfı.

### Sınıflar (isimler bağlayıcı; iç ayrıntılar senin)
- EffectParam { Name, Label, Type ("float"|"color"), double Min, Max, Default (float için), string DefaultColor (renk için), Description }
- ShaderParamParser (static) { ParamParseResult Parse(string sksl) }  ParamParseResult { bool Success; List<EffectParam> Params; List<string> Errors }
- EnvelopeSpec { int AttackMs, HoldMs, DecayMs; string Curve; int TotalMs; double Evaluate(double tMs); EnvelopeSpec Clone() }
- EffectMeta { Code, Name, Category, Blend, Description, EnvelopeSpec Envelope; static EffectMeta Parse(string json); string ToJson() }
- EffectDescriptor { EffectMeta Meta; string Sksl; List<EffectParam> Params;
                     static EffectDescriptor Create(string metaJson, string sksl) }  — params ShaderParamParser'dan; hata → FormatException (Türkçe)
- PresetValues { Dictionary<string,float> Floats; Dictionary<string,string> Colors; EnvelopeSpec Envelope;
                 static PresetValues FromDefaults(EffectDescriptor d); static PresetValues Parse(string json, EffectDescriptor d); string ToJson() }
- EffectCompiler (static) { string Prelude; int PreludeLineCount; CompileResult Compile(string userSksl) }
  CompileResult { bool Success; CompiledEffect Effect; List<CompileError> Errors; string RawError }
- CompiledEffect : IDisposable { SKRuntimeEffect Native; IReadOnlyList<string> UniformNames }
- EffectInstance { CompiledEffect Effect; EffectDescriptor Descriptor; PresetValues Values; double StartSeconds;
                   float Intensity = 1; float Mix = 1; int Seed = 0; bool IsActiveAt(double timeSeconds) }
  aktif: 0 <= (t - Start)*1000 < Values.Envelope.TotalMs
  Mix (0..1): "kuru/ıslak" karışım — efektin çıktısı girdinin üstüne Mix opaklığıyla bindirilir. Shader'ın haberi olmaz (motor yapar).
- EffectChain : IDisposable { List<EffectInstance> Items; double Fps = 30;
                 void Render(SKBitmap source, SKBitmap destination, double timeSeconds);
                 void Render(byte[] bgraIn, byte[] bgraOut, int width, int height, double timeSeconds); }
  - Aktif efektleri Items SIRASIYLA uygula (sıra önemlidir: önce bükme sonra renk ≠ tersi): kare → efekt1 → ara yüzey → efekt2 …
    İki ara SKBitmap ile ping-pong; boyut değişirse yeniden oluştur. Aktif efekt yoksa kaynağı hedefe kopyala.
  - Bayt dizili sürüm: BGRA8888, Premul (kareler opak). Marshal.Copy ile.
  - Her efekt: SKRuntimeShaderBuilder; image = önceki yüzeyin SKImage'ı .ToShader(Clamp, Clamp); hedefe tek DrawRect.
  - SKImage/SKShader/SKPaint/builder nesnelerini dispose et (uzun dışa aktarmada bellek sızmasın).
- BuiltInEffects (static) { IReadOnlyList<BuiltInEffect> LoadAll(); }  BuiltInEffect { Code, Sksl, MetaJson, EffectDescriptor Descriptor }
  Gömülü .sksl/.json çiftlerini okur (UTF-8). _prelude.sksl bir efekt DEĞİLDİR, EffectCompiler.Prelude buradan gelir.

### Zarf (EnvelopeSpec.Evaluate) — formül BAĞLAYICI
  A = AttackMs, H = HoldMs, D = DecayMs, t = ms
  t < 0 veya t >= A+H+D           → 0
  t < A  (A > 0):  x = t/A;  env = 1 - (1-x)^2          (hızlı yükselen "ease-out": vuruş hissi)
  t < A+H:         env = 1
  aksi:            x = (t-A-H)/D;   E(x) = (e^(-ln(100)·x) - 0.01) / 0.99    (üstel sönüm, x=1'de tam 0)
     "exp":    env = E(x)
     "linear": env = 1 - x
     "smooth": env = 1 - x²(3 - 2x)          (yumuşak başlar, yumuşak biter)
     "bounce": env = E(x) · |cos(3πx)|        (sönerken 2 kez sekerek söner: top sekmesi hissi)
  Bilinmeyen curve → "exp".
  Neden tepe 0 ms'de değil: gerçek darbelerde tepe 1–2 kare sonra gelir (33–67 ms); anında tepe yapay hissettirir.

### Dosyalar — metinleri AYNEN kullan (başmühendis derleyip render ederek doğruladı)

BuiltIn\_prelude.sksl
---
// ===== Hazır yardımcılar (motor her efektin başına ekler) =====
// hash: (x,y) -> [0,1) sözde rastgele sayı. Aynı girdi = aynı çıktı (belirlenimli).
float hash12(float2 p) {
    float3 p3 = fract(float3(p.x, p.y, p.x) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}
// value noise: komşu ızgara noktalarının hash'ini yumuşakça karıştırır -> pürüzsüz rastgele dalgalanma
float noise2(float2 p) {
    float2 i = floor(p);
    float2 f = fract(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = hash12(i);
    float b = hash12(i + float2(1.0, 0.0));
    float c = hash12(i + float2(0.0, 1.0));
    float d = hash12(i + float2(1.0, 1.0));
    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}
// vektörü a radyan döndür
float2 rotate2(float2 v, float a) {
    float s = sin(a);
    float c = cos(a);
    return float2(c * v.x - s * v.y, s * v.x + c * v.y);
}
// SDF: noktanın şekil kenarına işaretli uzaklığı (<0 içeride)
float sdCircle(float2 p, float r) { return length(p) - r; }
float sdRing(float2 p, float r, float w) { return abs(length(p) - r) - w; }
float sdBox(float2 p, float2 b) { float2 d = abs(p) - b; return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0); }
// algısal parlaklık (Rec.709)
half luma(half3 c) { return dot(c, half3(0.2126, 0.7152, 0.0722)); }
// ===== Yardımcılar sonu =====
---

BuiltIn\shake.sksl
---
// Shake (sarsıntı): görüntüyü zarfla sönen bir titreşimle kaydırır.
// Görsel: tepe anında görüntü 'amplitude' piksel kadar sağa-sola/yukarı-aşağı titrer, uEnv düştükçe durulur.
uniform shader image;
uniform float2 uResolution;
uniform float uTime;
uniform float uEnv;
uniform float uIntensity;
uniform float amplitude;   // @label "Genlik (px)" @min 0 @max 80 @default 12 @desc "Tepe anındaki en büyük kayma, piksel."
uniform float frequency;   // @label "Frekans (Hz)" @min 1 @max 40 @default 14 @desc "Saniyedeki salınım sayısı; yüksek = sert titreme."

half4 main(float2 p) {
    float a = amplitude * uEnv * uIntensity;
    // x ve y farklı frekans + faz: daire çizmek yerine düzensiz, "el kamerası" gibi titrer
    float2 off = float2(sin(6.2831853 * frequency * uTime),
                        sin(6.2831853 * frequency * 1.37 * uTime + 1.7)) * a;
    // Kaydırınca kenarda boşluk görünmesin diye görüntüyü tam o kadar büyüt
    float2 c = uResolution * 0.5;
    float s = 1.0 + 2.0 * a / min(uResolution.x, uResolution.y);
    return image.eval(c + (p - c) / s + off);
}
---
BuiltIn\shake.json
{ "code": "shake", "name": "Sarsıntı", "category": "Darbe", "blend": "normal",
  "description": "Görüntüyü sönümlü bir titreşimle sarsar; darbe ve patlama anları için.",
  "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" } }

BuiltIn\flash.sksl
---
// Flash (parlama): görüntüyü flaş rengine doğru karıştırır.
// Görsel: tepe anında ekran 'strength' oranında flaş rengine yaklaşır, uEnv ile söner.
uniform shader image;
uniform float uEnv;
uniform float uIntensity;
uniform float strength;  // @label "Güç" @min 0 @max 1 @default 0.85 @desc "Tepe anında görüntünün flaş rengine ne kadar yaklaşacağı."
uniform half3 color;     // @color @label "Renk" @default #FFF2C0 @desc "Flaşın rengi; sıcak beyaz doğal görünür."

half4 main(float2 p) {
    half4 c = image.eval(p);
    float k = clamp(strength * uEnv * uIntensity, 0.0, 1.0);
    c.rgb = mix(c.rgb, color, half(k));
    return c;
}
---
BuiltIn\flash.json
{ "code": "flash", "name": "Flaş", "category": "Darbe", "blend": "normal",
  "description": "Ekranı bir anlığına flaş rengiyle aydınlatır, hızla söner.",
  "envelope": { "attackMs": 33, "holdMs": 0, "decayMs": 250, "curve": "exp" } }

BuiltIn\rgbsplit.sksl
---
// RGB kayma (kromatik sapma): kırmızı ve mavi kanalı zıt yönlere kaydırır.
// Görsel: kenarlarda kırmızı/camgöbeği saçaklar; tepe anında 'shift' piksel, uEnv ile toparlanır.
uniform shader image;
uniform float uEnv;
uniform float uIntensity;
uniform float shift;   // @label "Kayma (px)" @min 0 @max 60 @default 10 @desc "Kırmızı ve mavi kanalın birbirinden uzaklığı."
uniform float angle;   // @label "Açı (°)" @min 0 @max 360 @default 0 @desc "Kayma yönü; 0 yatay, 90 dikey."

half4 main(float2 p) {
    float s = shift * uEnv * uIntensity;
    float r = radians(angle);
    float2 d = float2(cos(r), sin(r)) * s;
    half4 c = image.eval(p);
    c.r = image.eval(p + d).r;
    c.b = image.eval(p - d).b;
    return c;
}
---
BuiltIn\rgbsplit.json
{ "code": "rgbsplit", "name": "RGB Kayma", "category": "Renk", "blend": "normal",
  "description": "Renk kanallarını ayırarak lens/darbe hissi veren kromatik sapma.",
  "envelope": { "attackMs": 40, "holdMs": 60, "decayMs": 350, "curve": "smooth" } }

## Oluşturulacak proje: C:\Proje\tools\EffectsSandbox\EffectsSandbox.csproj
- net48 konsol, PlatformTarget x64, MyProject.Effects'e ProjectReference. İki çözüme de ekle.
- Argüman olarak isteğe bağlı bir PNG yolu alır; yoksa 854x480 test görüntüsünü kendisi çizer:
  koyu lacivert→mor dikey gradyan, 40 px'lik yarı saydam açık gri dama deseni, ortada turuncu (#FFA500) daire (r=90),
  sol üstte beyaz "MathFX" yazısı.
- Çıktı klasörü: %TEMP%\EffectsSandbox (her çalıştırmada temizle).
- Yaptıkları (sonuçları konsola yaz, her kontrol için GEÇTİ/KALDI):
  1. BuiltInEffects.LoadAll → her efekt: derleme sonucu, uniform listesi, ayrıştırılan parametreler (ad, tip, aralık, default).
     Beklenen: shake 2 float, flash 1 float + 1 color (#FFF2C0), rgbsplit 2 float.
  2. Parametre ayrıştırıcı testleri: (a) @min/@max'sız float → 0..1; (b) "uniform float2 pos; // @label \"Konum\"" → hata mesajı;
     (c) "@default 0,5" gibi virgüllü değer → hata ya da uyarı (sessizce 0 OLMAMALI).
  3. Zarf tablosu: 40/0/300 için t = 0, 20, 40, 190, 339, 340 ms → beklenen 0 / 0.75 / 1 / 0.0909 / <0.002 / 0.
     linear ve smooth için x=0.5 → 0.5. bounce için x=1/3 → 0.2075 (±0.001), x=0.5 → 0 (±0.001).
  4. Satır düzeltme: EffectCompiler.Compile("uniform shader image;\nhalf4 main(float2 p) {\n  return undefinedVar;\n}\n")
     → Success=false, Errors[0].Line == 3.
  5. "Darbe" zinciri: shake @0.10 sn, flash @0.10 sn (color #FFE0A0), rgbsplit @0.10 sn, shake @0.35 sn
     (Intensity 0.6, amplitude 20, curve "bounce", Seed 7). t = 0.00, 0.05, …, 0.75 sn (16 kare) → frame_XX.png ve
     4x4 kontak sayfası sheet.png (her hücre 1/4 boyut, köşesinde "t=0.15" etiketi).
  6. Mix testi: tek flash efektiyle Mix=0 → çıktı girdiyle bayt bayt aynı; Mix=1 ile farklı.
  7. Belirlenimlilik: aynı zinciri İKİ AYRI EffectChain örneğiyle sıfırdan kurup 16 kareyi render et; tüm baytların SHA-256 özetleri aynı.
  8. Hız: 854x480'de 4 efekt aktifken (t=0.12) 60 kare, ortalama ms/kare.
  Sonunda "TÜM KONTROLLER GEÇTİ" ya da kalanlar; çıkış kodu 0/1.

## DOKUNMA
- Mevcut projeler (Entities, Helpers, DAL, BLL, UI) — referans ekleme, değiştirme
- C:\Proje\_PLANLAMA içinde yalnızca bu dosyanın (GOREVLER\G05_efekt_motoru.md) "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Hedef değerler
- Zarf ve satır numarası değerleri yukarıdaki gibi (±0.001)
- sheet.png'de: t=0.00 ve 0.05'te efekt YOK; 0.15 civarında en güçlü (sıcak beyazımsı flaş, renk saçakları, kayma);
  0.40 civarında ikinci, daha hafif ve sekerek sönen sarsıntı; 0.75'te tamamen sakin
- Hız 854x480, 4 efekt: < 33 ms/kare. Değilse raporla, hata sayılmaz.

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata (başka bir görev aynı anda derliyorsa "dosya kullanımda" hatasında biraz bekleyip tekrar dene)
- [ ] EffectsSandbox: "TÜM KONTROLLER GEÇTİ", çıkış kodu 0
- [ ] sheet.png'yi açıp (görüntü okuyabiliyorsan) hedef değerlerdeki gözlemleri doğruladın; okuyamıyorsan raporda belirt
- [ ] Yeni projeler iki çözüm dosyasında da var
- [ ] Shader/prelude dosyaları prompttaki metinle aynı (değiştirdiysen nedenini raporla)

## Bitince
C:\Proje\_PLANLAMA\GOREVLER\G05_efekt_motoru.md dosyasının en altındaki "WORKER RAPORU" bölümünü doldur:
değişen/eklenen dosyalar, "Bitti sayılır" ✅/❌, EffectsSandbox konsol çıktısının tamamı, sheet.png'nin tam yolu,
derleme özeti, `git status --short`, sorunlar/tahminler, ve öğrenciye 4–8 cümlelik "Ne öğrendik?"
(zarf neden motor tarafında, parametreler neden koddan okunuyor, ping-pong yüzey nedir, image.eval neden piksel koordinatı alır,
shake'te neden büyütme var, belirlenimlilik ve tohum neden önemli).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: yalnız bildirilen uniform'lar atanıyor mu; dispose'lar; ping-pong boyut değişimi; Mix gerçekten motor tarafında;
  ayrıştırıcıda InvariantCulture; satır düzeltmesi prelude satır sayısını dosyadan hesaplıyor mu (sabit 31 yazılmamalı).
- Doğrulanmış: prelude 31 satır, hata "error: 34: ..." → 3; half3 için float[3] ataması; uFrame/uSeed ile hash çalışıyor.
- sheet.png'yi kendim de açıp bakacağım.
- G03 `BuiltInEffects.LoadAll` ile DB senkronlayacak (SkslCode + meta JSON → `ParamSchemaJson` sütunu; parametreler koddan).
- G06 `EffectChain.Render(byte[]...)` ile FrameReader'ı bağlayacak; G12 shader editörü `EffectCompiler` + `ShaderParamParser` kullanacak.

---

## WORKER RAPORU
_(worker dolduracak)_

**Değişen / eklenen dosyalar:**

**Bitti sayılır:**

**EffectsSandbox çıktısı:**

**sheet.png yolu:**

**Derleme:**

**git status --short:**

**Sorunlar / tahminler:**

**Ne öğrendik?**

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_
