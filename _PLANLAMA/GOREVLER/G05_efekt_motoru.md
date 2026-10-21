# G05 · Efekt motoru (`MyProject.Effects`) + 3 yerleşik efekt + EffectsSandbox

| Alan | Değer |
|---|---|
| Dalga | 1 (bağımsız) |
| Bağımlılık | — |
| Boyut | orta–büyük |
| Durum | 📝 prompt hazır (v3: K-018 çözünürlük, K-019 tek dosya, K-021 tohum/birim; builder dispose tuzağı) |

> **Öğrenciye:** `PROMPT` bölümündeki ``` içini yeni bir sohbette Sonnet'e yapıştır. Bitince bana "G05 bitti" de.
> G04 ile aynı anda yürütme (ikisi de .sln'ye proje ekler). G01 veya G02 ile aynı anda olabilir.
> Bu görev projenin kalbi; çıktısındaki `sheet.png`'ye mutlaka sen de bak.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA)
- Önce C:\Proje\CLAUDE.md'yi oku (kod kuralları, C# 7.3, UTF-8, katmanlar, tuzaklar, check.ps1).
- EFEKT DOSYA BİÇİMİNİN TEK TANIMI: C:\Proje\docs\EFEKT_YAZMA.md — baştan sona oku. Motor bu belgeye uymak zorunda.
  Belgeyi DEĞİŞTİRME; belgeyle bu prompt arasında çelişki görürsen bu prompta uy ve raporda yaz.
- Öğrenci shader/VFX matematiğini öğreniyor: formüllerin GÖRSEL olarak ne yaptığını yorumlarda kısaca anlat.

## Görev
Video karelerine "matematiksel efekt" uygulayan motoru yaz. Her efekt = TEK bir .sksl dosyası: başta /*{ JSON }*/ üst bilgi,
uniform satırlarında // @ işaretli parametreler, sonra SkSL kodu. Efekt başına ayrı C# sınıfı YAZILMAZ; motor geneldir.
Bu katman veritabanını ve ffmpeg'i BİLMEZ; girdi/çıktı SKBitmap veya ham BGRA bayt dizisidir.

Temel fikir "dalga × zarf": zarf (envelope) efektin "ne zaman ve ne kadar güçlü" olduğunu söyleyen 0..1 eğridir;
motor C#'ta hesaplar ve shader'a uEnv olarak verir. Shader yalnızca uEnv ile çarpar, zamanı dert etmez.

Dört ilke:
1) PARAMETRELER KODDAN OKUNUR: kaydırıcılar uniform satırlarındaki işaretlerden otomatik oluşacak (UI sonraki görev).
2) BELİRLENİMLİLİK: aynı girdi + ayar + zaman = bayt bayt aynı çıktı. Rastgelelik yalnızca hash(konum, uFrame, uSeed);
   System.Random YASAK. Önizleme ile dışa aktarma bu sayede birebir aynı olur.
3) ÇÖZÜNÜRLÜKTEN BAĞIMSIZLIK: önizleme 480p, dışa aktarma 1080p'de çizilir. "@unit px" parametreleri 1080p pikselidir;
   motor shader'a vermeden önce değeri (kare yüksekliği / 1080) ile çarpar. Yoksa 12 px'lik sarsıntı 1080p'de 2,25 kat zayıf görünür.
4) HER ŞEY METİN/VERİ: ileride yapay zekâ araçları da efekt yazıp okuyacak; hatalar anlaşılır Türkçe ve satır numaralı.

## Oluşturulacak proje: C:\Proje\MyProject.Effects\MyProject.Effects.csproj
- net48 class library, SDK tarzı. NuGet: SkiaSharp 3.116.1, Newtonsoft.Json 13.0.3. Proje referansı YOK.
- BuiltIn\* gömülü kaynak (<EmbeddedResource Include="BuiltIn\**\*" />).
- dotnet sln MyProject.sln add ... ve dotnet sln MyProject.slnx add ... ile iki çözüme de ekle.

### Standart uniform'lar — tablo docs\EFEKT_YAZMA.md §4'te (image, uResolution, uTime, uDuration, uProgress, uEnv, uIntensity, uSeed, uFrame, uScale)
- uFrame = floor(zaman_sn * Fps + 0.5) (küresel). uScale = yükseklik / 1080. uSeed = EffectInstance.Seed.
- KRİTİK: Skia, shader'da bildirilmemiş bir uniform'u builder'a vermeye izin vermez. Yalnızca SKRuntimeEffect.Uniforms
  (string isim listesi) içindeki isimleri ata. ("image" Children listesindedir.)

### KRİTİK SkiaSharp 3.116.1 TUZAĞI (başmühendis spike'ında bulundu)
SKRuntimeShaderBuilder'ı DISPOSE ETMEK, bağlı SKRuntimeEffect'i de yok eder; efekt bir daha kullanılınca süreç
AccessViolationException ile ÇÖKER (try/catch yakalayamaz). Doğru kullanım (doğrulandı, 300 karede bellek sabit):
- Her CompiledEffect İÇİN TEK bir SKRuntimeShaderBuilder oluştur ve ömrü boyunca tekrar kullan; her karede
  Children["image"] ve Uniforms[...] değerlerini güncelle, builder.Build() ile shader al, çizimden sonra O SHADER'I dispose et.
- Builder yalnızca CompiledEffect.Dispose içinde (efektle birlikte) dispose edilir. Builder'ı "using" içine ALMA.
- Children["image"] için verdiğin önceki SKShader'ı (image.ToShader(...)) bir alanda tut ve yenisini atadıktan sonra dispose et.
- SKRuntimeEffect.CreateShader başarısızsa null döner (hata metni out parametresinde): null efektle builder KURMA.

### Dosya ayrıştırma (EffectSource)
- Üst bilgi: dosya başındaki /*{ ... }*/ bloğu. Regex: \A\s*/\*\s*(\{.*?\})\s*\*/ (Singleline). Yoksa anlaşılır hata
  ("Efekt dosyası /*{ ... }*/ üst bilgisiyle başlamalı").
- Üst bilgi KODDAN SİLİNMEZ: dosyanın tamamı derlenir (yorum olduğu için Skia görmezden gelir). Böylece hata satırları
  kullanıcının dosyasındaki satırlarla birebir aynı olur.
- Alanlar ve kurallar docs §3: schemaVersion (yoksa 1; 1'den büyükse "desteklenmeyen sürüm" hatası), code
  (^[a-z][a-z0-9_]*$ değilse hata), name, category, description, blend (yalnız "normal"; başka değer → hata), envelope, source, license.
- Parametre işaretleri docs §5. Ayrıştırma: her satırda ^\s*uniform\s+(\w+)\s+(\w+)\s*;\s*(//(.*))?$ ve yorumdaki @etiketler.
  "u"+büyük harfle başlayan uniform'lar ve "shader" tipindekiler standarttır, parametre DEĞİLDİR.
  Desteklenmeyen tip → anlaşılır Türkçe hata ("'pos' parametresinin tipi (float2) henüz desteklenmiyor. Desteklenen: float, half3/float3 + @color").
  Sayılar CultureInfo.InvariantCulture ile; "@default 0,5" gibi virgüllü değer → hata (sessizce 0 OLMAMALI).

### Hazır yardımcılar (prelude)
- BuiltIn\_prelude.sksl (metni aşağıda) HER efekt kodunun BAŞINA eklenerek derlenir. Prelude metni "\n" ile bitmiyorsa
  sonuna "\n" EKLE (yoksa son yorum satırı kullanıcının ilk satırıyla birleşir ve /*{ yorum içinde kalır — spike'ta görüldü).
- Satır düzeltme: Skia hatası birden çok satır içerebilir; her "error: <N>: <mesaj>" satırı için kullanıcı satırı = N − prelude
  satır sayısı. Prelude satır sayısını DOSYADAN hesapla (sabit yazma). ≤ 0 ise "yardımcı kütüphanede" diye belirt.
  CompileError { int Line; string Message } listesi + ham metin RawError.

### Preset değerleri JSON (veritabanında/projede saklanacak; bu katman ayrıştırır/üretir)
{ "schemaVersion": 1, "params": { "amplitude": 20, "color": "#FFE0A0" },
  "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 500, "curve": "exp" } }
- schemaVersion yoksa 1. Eksik parametre → default. Bilinmeyen parametre adı → yok sayılır AMA PresetValues.Warnings listesine
  "bilinmeyen parametre 'amplitud' — bunu mu demek istediniz: 'amplitude'?" (Levenshtein ≤ 2 olan en yakın ad) eklenir.
- float değerler min..max'a sıkıştırılır; renk geçersizse default. envelope yoksa üst bilginin zarfı.
- Değer sayı ya da "#RRGGBB" dışında bir şeyse (ör. ileride {"keys":[...]}) → anlaşılır hata ("animasyonlu değer henüz desteklenmiyor").

### Sınıflar (isimler bağlayıcı; iç ayrıntılar senin)
- EffectParam { Name, Label, Type ("float"|"color"), double Min, Max, Default, string DefaultColor, string Unit ("px" | null), Description }
- EffectMeta { int SchemaVersion; Code, Name, Category, Description, Blend, Source, License; EnvelopeSpec Envelope }
- EffectDescriptor { EffectMeta Meta; string Sksl (dosyanın tamamı); List<EffectParam> Params;
                     static DescriptorResult Parse(string sksl); string ToJson() }
  DescriptorResult { bool Success; EffectDescriptor Descriptor; List<string> Errors }   (exception fırlatma; hataları topla)
  ToJson(): meta + params'ı JSON olarak döker (veritabanında "DescriptorJson" önbelleği ve yapay zekâ için katalog dökümü).
- EnvelopeSpec { int AttackMs, HoldMs, DecayMs; string Curve; int TotalMs; double Evaluate(double tMs); EnvelopeSpec Clone() }
- PresetValues { Dictionary<string,float> Floats; Dictionary<string,string> Colors; EnvelopeSpec Envelope; List<string> Warnings;
                 static PresetValues FromDefaults(EffectDescriptor d); static PresetValues Parse(string json, EffectDescriptor d); string ToJson() }
- EffectCompiler (static) { string Prelude; int PreludeLineCount; CompileResult Compile(string sksl) }
  CompileResult { bool Success; CompiledEffect Effect; List<CompileError> Errors; string RawError }
- CompiledEffect : IDisposable { SKRuntimeEffect Native; IReadOnlyList<string> UniformNames; (içeride tek builder — yukarıdaki tuzak) }
- EffectInstance { CompiledEffect Effect; EffectDescriptor Descriptor; PresetValues Values; double StartSeconds;
                   float Intensity = 1; float Mix = 1; int Seed; bool IsActiveAt(double timeSeconds) }
  aktif: 0 <= (t - Start)*1000 < Values.Envelope.TotalMs. Seed'in kalıcı ataması üst katmanın (Engine) işi; burada yalnız kullanılır.
  Mix (0..1): efektin çıktısı girdinin üstüne Mix opaklığıyla bindirilir. Shader'ın haberi olmaz (motor yapar).
- EffectChain : IDisposable { List<EffectInstance> Items; double Fps = 30;
                 void Render(SKBitmap source, SKBitmap destination, double timeSeconds);
                 void Render(byte[] bgraIn, byte[] bgraOut, int width, int height, double timeSeconds); }
  - Aktif efektleri Items SIRASIYLA uygula (sıra önemlidir: önce bükme sonra renk ≠ tersi): kare → efekt1 → ara yüzey → efekt2 …
    İki ara SKBitmap ile ping-pong; boyut değişirse yeniden oluştur. Aktif efekt yoksa kaynağı hedefe kopyala.
  - Parametre atarken: Unit == "px" ise değer × (yükseklik / 1080).
  - Bayt dizili sürüm: BGRA8888, Premul (kareler opak). Marshal.Copy ile.
  - image = önceki yüzeyin SKImage'ı .ToShader(Clamp, Clamp); hedefe tek DrawRect. SKImage/SKShader/SKPaint dispose (builder HARİÇ).
- BuiltInEffects (static) { IReadOnlyList<BuiltInEffect> LoadAll(); }  BuiltInEffect { Code, Sksl, EffectDescriptor Descriptor }
  Gömülü .sksl dosyalarını okur (UTF-8). _prelude.sksl bir efekt DEĞİLDİR, EffectCompiler.Prelude buradan gelir.
  Dosya adı (uzantısız) ile üst bilgideki code aynı olmalı; değilse hata.

### Zarf (EnvelopeSpec.Evaluate) — formül BAĞLAYICI
  A = AttackMs, H = HoldMs, D = DecayMs, t = ms
  t < 0 veya t >= A+H+D           → 0
  t < A  (A > 0):  x = t/A;  env = 1 - (1-x)^2          (hızlı yükselen "ease-out": vuruş hissi)
  t < A+H:         env = 1
  aksi:            x = (t-A-H)/D;   E(x) = (e^(-ln(100)·x) - 0.01) / 0.99    (üstel sönüm, x=1'de tam 0)
     "exp":    env = E(x)
     "linear": env = 1 - x
     "smooth": env = 1 - x²(3 - 2x)
     "bounce": env = E(x) · |cos(3πx)|
  Bilinmeyen curve → "exp".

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
/*{
  "schemaVersion": 1,
  "code": "shake",
  "name": "Sarsıntı",
  "category": "Darbe",
  "description": "Görüntüyü sönümlü bir titreşimle sarsar; darbe ve patlama anları için.",
  "blend": "normal",
  "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" }
}*/
// Shake (sarsıntı): görüntüyü zarfla sönen bir titreşimle kaydırır.
// Görsel: tepe anında görüntü 'amplitude' piksel kadar sağa-sola/yukarı-aşağı titrer, uEnv düştükçe durulur.
uniform shader image;
uniform float2 uResolution;
uniform float uTime;
uniform float uEnv;
uniform float uIntensity;
uniform float amplitude;   // @label "Genlik (px)" @unit px @min 0 @max 80 @default 12 @desc "Tepe anındaki en büyük kayma (1080p pikseli)."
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

BuiltIn\flash.sksl
---
/*{
  "schemaVersion": 1,
  "code": "flash",
  "name": "Flaş",
  "category": "Darbe",
  "description": "Ekranı bir anlığına flaş rengiyle aydınlatır, hızla söner.",
  "blend": "normal",
  "envelope": { "attackMs": 33, "holdMs": 0, "decayMs": 250, "curve": "exp" }
}*/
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

BuiltIn\rgbsplit.sksl
---
/*{
  "schemaVersion": 1,
  "code": "rgbsplit",
  "name": "RGB Kayma",
  "category": "Renk",
  "description": "Renk kanallarını ayırarak lens/darbe hissi veren kromatik sapma.",
  "blend": "normal",
  "envelope": { "attackMs": 40, "holdMs": 60, "decayMs": 350, "curve": "smooth" }
}*/
// RGB kayma (kromatik sapma): kırmızı ve mavi kanalı zıt yönlere kaydırır.
// Görsel: kenarlarda kırmızı/camgöbeği saçaklar; tepe anında 'shift' piksel, uEnv ile toparlanır.
uniform shader image;
uniform float uEnv;
uniform float uIntensity;
uniform float shift;   // @label "Kayma (px)" @unit px @min 0 @max 60 @default 10 @desc "Kırmızı ve mavi kanalın birbirinden uzaklığı (1080p pikseli)."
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

## Oluşturulacak proje: C:\Proje\tools\EffectsSandbox\EffectsSandbox.csproj
- net48 konsol, PlatformTarget x64, MyProject.Effects'e ProjectReference. İki çözüme de ekle.
- Argümansız çalışır (check.ps1 böyle çağırır). İsteğe bağlı bir PNG yolu alabilir; yoksa test görüntüsünü kendisi çizer
  (herhangi bir W×H için, öğeler W/854 oranında ölçeklenir): koyu lacivert→mor dikey gradyan, 40 px'lik yarı saydam açık gri
  dama deseni, ortada turuncu (#FFA500) daire (r=90), sol üstte beyaz "MathFX" yazısı.
- Çıktı klasörü: %TEMP%\EffectsSandbox (her çalıştırmada temizle).
- Yaptıkları (sonuçları konsola yaz, her kontrol için GEÇTİ/KALDI):
  1. BuiltInEffects.LoadAll → her efekt: code, derleme sonucu, uniform listesi, parametreler (ad, tip, aralık, default, unit).
     Beklenen: shake 2 float (amplitude unit=px), flash 1 float + 1 color (#FFF2C0), rgbsplit 2 float (shift unit=px).
  2. Ayrıştırıcı testleri (hepsi anlaşılır hata ya da beklenen değer): (a) @min/@max'sız float → 0..1; (b) "uniform float2 pos;" → tip hatası;
     (c) "@default 0,5" → hata; (d) üst bilgisiz dosya → üst bilgi hatası; (e) "code": "Shake!" → code hatası;
     (f) PresetValues.Parse('{"params":{"amplitud":20}}', shake) → Warnings içinde "amplitude" önerisi.
  3. Zarf tablosu: 40/0/300 için t = 0, 20, 40, 190, 339, 340 ms → beklenen 0 / 0.75 / 1 / 0.0909 / <0.002 / 0.
     linear ve smooth için x=0.5 → 0.5. bounce için x=1/3 → 0.2075 (±0.001), x=0.5 → 0 (±0.001).
  4. Satır düzeltme: (a) EffectCompiler.Compile("uniform shader image;\nhalf4 main(float2 p) {\n  return undefinedVar;\n}\n")
     → Success=false, Errors içinde Line == 3. (b) shake.sksl metninde 21. satırı (main'in ilk satırı) "    float a = undefinedVar;"
     yap → Errors içinde Line == 21 (üst bilgi dahil dosya satırı).
  5. "Darbe" zinciri (854x480): shake @0.10 sn, flash @0.10 sn (color #FFE0A0), rgbsplit @0.10 sn, shake @0.35 sn
     (Intensity 0.6, amplitude 20, curve "bounce", Seed 7); diğerlerinin Seed'i 1, 2, 3. t = 0.00, 0.05, …, 0.75 sn (16 kare)
     → frame_XX.png ve 4x4 kontak sayfası sheet.png (her hücre 1/4 boyut, köşesinde "t=0.15" etiketi).
  6. Mix testi: tek flash efektiyle Mix=0 → çıktı girdiyle bayt bayt aynı; Mix=1 ile farklı.
  7. Belirlenimlilik: aynı zinciri İKİ AYRI EffectChain örneğiyle sıfırdan kurup 16 kareyi render et; tüm baytların SHA-256 özetleri aynı.
  8. ÇÖZÜNÜRLÜK: test görüntüsünü 1920x1080 çiz, Mitchell (SKCubicResampler.Mitchell) ile 854x480'e küçült → iki kaynak.
     Yalnız shake (amplitude 12, Seed 1) ile t = 0.03, 0.05, 0.08 sn'de ikisini de render et; 1080 sonucunu aynı yöntemle
     854x480'e küçült ve 480 sonucuyla karşılaştır: RGB ortalama mutlak fark < 2.0 (başmühendis ölçümü ≈ 0.6; ölçeklemesiz ≈ 14–17).
  9. Dayanıklılık: aynı CompiledEffect ile 300 kare render; çökme yok, GC sonrası bellek 100. ve 300. karede ±50 MB içinde.
  10. Hız: 854x480'de 4 efekt aktifken (t=0.12) 60 kare, ortalama ms/kare.
  Sonunda "TÜM KONTROLLER GEÇTİ" ya da kalanlar; çıkış kodu 0/1.

## DOKUNMA
- Mevcut projeler (Entities, Helpers, DAL, BLL, UI) — referans ekleme, değiştirme
- C:\Proje\docs\, C:\Proje\CLAUDE.md, C:\Proje\check.ps1 — değiştirme (sorun görürsen raporda yaz)
- C:\Proje\_PLANLAMA içinde yalnızca bu dosyanın (GOREVLER\G05_efekt_motoru.md) "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Hedef değerler
- Zarf ve satır numarası değerleri yukarıdaki gibi (±0.001)
- sheet.png'de: t=0.00 ve 0.05'te efekt YOK; 0.15 civarında en güçlü (sıcak beyazımsı flaş, renk saçakları, kayma);
  0.40 civarında ikinci, daha hafif ve sekerek sönen sarsıntı; 0.75'te tamamen sakin
- Hız 854x480, 4 efekt: < 33 ms/kare. Değilse raporla, hata sayılmaz.

## Bitti sayılır
- [ ] powershell -NoProfile -ExecutionPolicy Bypass -File C:\Proje\check.ps1 → derleme 0 hata, tüm sandbox'lar GEÇTİ, çıkış kodu 0
      (başka bir görev aynı anda derliyorsa "dosya kullanımda" hatasında biraz bekleyip tekrar dene)
- [ ] EffectsSandbox: "TÜM KONTROLLER GEÇTİ", çıkış kodu 0
- [ ] sheet.png'yi açıp (görüntü okuyabiliyorsan) hedef değerlerdeki gözlemleri doğruladın; okuyamıyorsan raporda belirt
- [ ] Yeni projeler iki çözüm dosyasında da var
- [ ] Shader/prelude dosyaları prompttaki metinle aynı (değiştirdiysen nedenini raporla)

## Bitince
C:\Proje\_PLANLAMA\GOREVLER\G05_efekt_motoru.md dosyasının en altındaki "WORKER RAPORU" bölümünü doldur:
değişen/eklenen dosyalar, "Bitti sayılır" ✅/❌, EffectsSandbox konsol çıktısının tamamı, sheet.png'nin tam yolu,
derleme özeti, `git status --short`, sorunlar/tahminler, ve öğrenciye 4–8 cümlelik "Ne öğrendik?"
(zarf neden motor tarafında, parametreler neden koddan okunuyor, ping-pong yüzey nedir, image.eval neden piksel koordinatı alır,
shake'te neden büyütme var, @unit px neden 1080p'ye göre ölçekleniyor, belirlenimlilik ve tohum neden önemli).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: yalnız bildirilen uniform'lar atanıyor mu; builder tek örnek ve `using` içinde değil mi; önceki child shader dispose;
  ping-pong boyut değişimi; Mix motor tarafında; `@unit px` ölçeği; InvariantCulture; prelude satır sayısı dosyadan; prelude sonu `\n`.
- Doğrulanmış (B-002, B-003): prelude 31 satır; üst bilgi kodda kalınca hata satırı = dosya satırı; half3 için float[3];
  builder dispose → AccessViolation; kalıcı builder 300 karede kararlı; çözünürlük farkı ölçekli 0.6 / ölçeksiz 14–17.
- sheet.png'yi kendim de açıp bakacağım.
- G03 `BuiltInEffects.LoadAll` ile DB senkronlayacak (`SkslCode` = dosya, `DescriptorJson` = `EffectDescriptor.ToJson()`).
- G06 (Engine) `EffectChain.Render(byte[]...)` ile FrameReader'ı bağlayacak, Seed atamasını yapacak; G12 shader editörü `EffectDescriptor.Parse` + `EffectCompiler` kullanacak.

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
