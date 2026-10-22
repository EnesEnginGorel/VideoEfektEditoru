# G05 · Efekt motoru (`MyProject.Effects`) + 3 yerleşik efekt + EffectsSandbox

| Alan | Değer |
|---|---|
| Dalga | 1 (bağımsız) |
| Bağımlılık | — |
| Boyut | orta–büyük |
| Durum | ✅ onaylandı |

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
**Değişen / eklenen dosyalar:**
- Yeni `MyProject.Effects\` (net48 sınıf kitaplığı): `MyProject.Effects.csproj`, `EnvelopeSpec.cs`, `EffectParam.cs`, `EffectMeta.cs`, `EffectDescriptor.cs` (+`DescriptorResult`), `PresetValues.cs` (+`PresetParseResult`), `EffectCompiler.cs` (+`CompileResult`, `CompileError`), `CompiledEffect.cs`, `EffectInstance.cs`, `EffectChain.cs`, `BuiltInEffects.cs` (+`BuiltInEffect`), `EffectFormatException.cs`, `TextHelp.cs` (iç yardımcı: Levenshtein, sayı yazımı, renk).
- Gömülü kaynaklar `MyProject.Effects\BuiltIn\`: `_prelude.sksl`, `shake.sksl`, `flash.sksl`, `rgbsplit.sksl` (prompttaki metinlerle aynı, değiştirmedim).
- Yeni `tools\EffectsSandbox\` (`EffectsSandbox.csproj`, `Program.cs`; x64 konsol).
- `MyProject.sln` ve `MyProject.slnx`: iki yeni proje eklendi (sandbox `tools` klasörü altında).
- Başka hiçbir dosyaya dokunmadım (docs, CLAUDE.md, check.ps1, mevcut projeler, commit yok).

**Bitti sayılır:**
- ✅ `check.ps1` → derleme 0 hata / 0 uyarı, 2 sandbox (EffectsSandbox + VideoSandbox) GEÇTİ, çıkış kodu 0
- ✅ EffectsSandbox: "TÜM KONTROLLER GEÇTİ" (73 kontrol), çıkış kodu 0
- ✅ sheet.png'yi açıp baktım (görüntü okuyabiliyorum): t=0.00/0.05/0.10 temiz; t=0.15'te sıcak beyazımsı flaş; 0.20–0.35'te kırmızı/yeşil renk saçakları ve kayma; 0.40'ta daha hafif sekerek sönen ikinci sarsıntı; 0.75'te tamamen sakin. frame_03 (t=0.15) ayrıca tam boyutta incelendi: flaş + RGB saçak + sarsıntı birlikte görünüyor.
- ✅ Yeni projeler iki çözüm dosyasında da var
- ✅ Shader/prelude dosyaları prompttaki metinle aynı
- ⚠️ Hız hedefi (< 33 ms/kare) AŞILDI: 854x480, 4 efekt ≈ 100 ms/kare. Prompt "hata sayılmaz, raporla" dediği için kontrol GEÇTİ sayıldı; ayrıntı aşağıda "Sorunlar".

**EffectsSandbox çıktısı:**
```
Çalışma klasörü: C:\Users\Gly\AppData\Local\Temp\EffectsSandbox

== 1. Yerleşik efektler: derleme, uniform listesi, parametreler ==
  Prelude: 31 satır, '\n' ile bitiyor: True
  GEÇTİ  Prelude satır sayısı dosyadan hesaplandı (31)  [satır=31]
  GEÇTİ  3 yerleşik efekt yüklendi (_prelude hariç)  [flash, rgbsplit, shake]
  GEÇTİ  flash: derlendi
    uniform'lar: uEnv, uIntensity, strength, color
    param strength: float [0..1] default=0.85 unit=- label="Güç"
    param color: color [0..0] default=#FFF2C0 unit=- label="Renk"
  GEÇTİ  rgbsplit: derlendi
    uniform'lar: uEnv, uIntensity, shift, angle
    param shift: float [0..60] default=10 unit=px label="Kayma (px)"
    param angle: float [0..360] default=0 unit=- label="Açı (°)"
  GEÇTİ  shake: derlendi
    uniform'lar: uResolution, uTime, uEnv, uIntensity, amplitude, frequency
    param amplitude: float [0..80] default=12 unit=px label="Genlik (px)"
    param frequency: float [1..40] default=14 unit=- label="Frekans (Hz)"
  GEÇTİ  shake: 2 float, amplitude unit=px
  GEÇTİ  shake: amplitude 0..80 default 12; frequency 1..40 default 14
  GEÇTİ  flash: 1 float + 1 color (#FFF2C0)
  GEÇTİ  rgbsplit: 2 float, shift unit=px
  GEÇTİ  Meta: shake zarfı 40/0/300 exp
  GEÇTİ  ToJson: code=shake, 2 parametre, kod metni yok
    shake.ToJson():
      { "schemaVersion": 1, "code": "shake", "name": "Sarsıntı", "category": "Darbe",
        "description": "...", "blend": "normal",
        "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" },
        "params": [ { "name": "amplitude", "label": "Genlik (px)", "type": "float", "min": 0.0, "max": 80.0, "default": 12.0, "unit": "px", "description": "..." },
                    { "name": "frequency", "label": "Frekans (Hz)", "type": "float", "min": 1.0, "max": 40.0, "default": 14.0, "description": "..." } ] }
      (konsolda girintili tam JSON basılıyor; burada kısaltıldı)

== 2. Ayrıştırıcı ve preset testleri ==
  GEÇTİ  (a) @min/@max'sız float → 0..1, default=0
  GEÇTİ  (a) @label "Çubuk" okundu (Türkçe karakter)
  GEÇTİ  (b) float2 → tip hatası  [Satır 2: 'pos' parametresinin tipi (float2) henüz desteklenmiyor. Desteklenen: float, half3/float3 + @color]
  GEÇTİ  (b) hata satır numarası içeriyor (Satır 2)
  GEÇTİ  (c) "@default 0,5" → hata  [Satır 2: 'k' için @default değeri '0,5' geçerli bir sayı değil. Ondalık ayırıcı virgül değil NOKTA olmalı (ör. 0.5).]
  GEÇTİ  (d) üst bilgisiz → anlaşılır hata  [Efekt dosyası /*{ ... }*/ üst bilgisiyle başlamalı. Örnek: ...]
  GEÇTİ  (e) code "Shake!" → code hatası  [Üst bilgi: 'code' ("Shake!") geçersiz. Küçük harfle başlamalı; yalnız a-z, 0-9 ve _ içermeli (ör. "shake", "film_grain").]
  GEÇTİ  (f) 'amplitud' → Warnings'te 'amplitude' önerisi  [bilinmeyen parametre 'amplitud' — bunu mu demek istediniz: 'amplitude'?]
  GEÇTİ  (f) bilinmeyen parametre sessizce değer atamadı (amplitude default 12)
  GEÇTİ  Preset: değerler min..max'a sıkıştırılır (80 ve 1)  [80,1]
  GEÇTİ  Preset: zarf eksik alanları efektin üst bilgisinden (40/0/500/exp)
  GEÇTİ  Preset: üst bilgi nesnesi ortak değil (Clone)
  GEÇTİ  Preset: renk okundu, strength default 0.85
  GEÇTİ  Preset: geçersiz renk → default + uyarı  ['color' geçerli bir renk değil ("kırmızı"); varsayılan #FFF2C0 kullanıldı. Biçim: "#RRGGBB".]
  GEÇTİ  Preset: animasyonlu değer → anlaşılır hata  [Parametre 'amplitude': animasyonlu değer henüz desteklenmiyor; düz bir sayı verin.]
  GEÇTİ  Preset.Parse hata varsa EffectFormatException fırlatır
  GEÇTİ  Preset: schemaVersion 2 → desteklenmeyen sürüm
  GEÇTİ  Preset: schemaVersion yoksa 1 sayılır
  GEÇTİ  Preset: ToJson → Parse gidiş-dönüş eşit
  GEÇTİ  Efekt: schemaVersion 2 → desteklenmeyen sürüm
  GEÇTİ  Efekt: blend "add" (henüz yok) → hata
  GEÇTİ  Efekt: @mn yazım hatası → '@min' önerisi  [Satır 2: 'k' parametresinde bilinmeyen işaret '@mn' — bunu mu demek istediniz: '@min'? Geçerli işaretler: ...]
  GEÇTİ  Efekt: UTF-8 BOM'lu dosya okunur
  GEÇTİ  Efekt: u+Büyük standart uniform'lar ve shader parametre sayılmaz

== 3. Zarf tablosu ==
  GEÇTİ  exp 40/0/300  t=0 ms → 0.00000 (beklenen 0)
  GEÇTİ  exp 40/0/300  t=20 ms → 0.75000 (beklenen 0.75)
  GEÇTİ  exp 40/0/300  t=40 ms → 1.00000 (beklenen 1)
  GEÇTİ  exp 40/0/300  t=190 ms → 0.09091 (beklenen 0.0909)
  GEÇTİ  exp 40/0/300  t=339 ms → 0.00016 (<0.002)
  GEÇTİ  exp 40/0/300  t=340 ms → 0.00000 (beklenen 0)
  GEÇTİ  t<0 → 0
  GEÇTİ  linear x=0.5 → 0.5  [0.5]
  GEÇTİ  smooth x=0.5 → 0.5  [0.5]
  GEÇTİ  bounce x=1/3 → 0.2075 (±0.001)  [0.2075]
  GEÇTİ  bounce x=0.5 → 0 (±0.001)  [0]
  GEÇTİ  hold aralığında 1 (t=70 ms)
  GEÇTİ  TotalMs = A+H+D
  GEÇTİ  Bilinmeyen curve → exp gibi
  GEÇTİ  Clone bağımsız kopya

== 4. Hata satırı düzeltme ==
    Ham Skia hatası: error: 34: unknown identifier 'undefinedVar' ⏎   return undefinedVar; ⏎          ^^^^^^^^^^^^ ⏎ 1 error
  GEÇTİ  (a) küçük dosya: Success=false, Errors içinde Line == 3  [Satır 3: unknown identifier 'undefinedVar']
    shake.sksl 21. satır (özgün): float a = amplitude * uEnv * uIntensity;
  GEÇTİ  shake.sksl 21. satırı main'in ilk satırı  [    float a = amplitude * uEnv * uIntensity;]
  GEÇTİ  (b) shake.sksl 21. satır bozuk → Errors içinde Line == 21  [Satır 21: unknown identifier 'undefinedVar' | Satır 24: unknown identifier 'a' | Satır 27: unknown identifier 'a' | Satır 28: unknown identifier 's' | Satır 28: unknown identifier 'off']
  GEÇTİ  Geçerli kod derlenir
  GEÇTİ  Birden çok hata satırı → hepsi listelenir, Line > 0  [Satır 4: expected expression, but found ';']

== 5. "Darbe" zinciri: 16 kare + kontak sayfası ==
    Kaynağa göre ort. mutlak fark (kare başına): 0.0 0.0 0.0 78.1 32.0 14.7 7.2 3.2 10.3 1.9 2.2 0.0 0.0 0.0 0.0 0.0
  GEÇTİ  t=0.00 ve 0.05: efekt yok (çıktı = girdi)  [0, 0]
  GEÇTİ  t=0.15 civarı en güçlü (fark t=0.10'dan ve 0.40'tan büyük)  [78.1 vs 10.3]
  GEÇTİ  t=0.40 civarı ikinci, daha hafif sarsıntı (0 < fark < t=0.15)  [10.3]
  GEÇTİ  t=0.75: tamamen sakin (çıktı = girdi)  [0]
  GEÇTİ  16 kare + sheet.png yazıldı
    sheet.png: C:\Users\Gly\AppData\Local\Temp\EffectsSandbox\sheet.png

== 6. Mix ==
  GEÇTİ  Mix=0 → çıktı girdiyle bayt bayt aynı
  GEÇTİ  Mix=1 → çıktı girdiden farklı  [ort. fark 101.6]
  GEÇTİ  Mix=0.5 → fark Mix=1'in yaklaşık yarısı  [51.0 ≈ 50.8]

== 7. Belirlenimlilik (SHA-256) ==
  GEÇTİ  İki ayrı zincir, 16 kare → SHA-256 özetleri aynı  [ilk özet EFBED194FA60… / EFBED194FA60…]
  GEÇTİ  Farklı zamanlar farklı çıktı verir (özetler tek değil)  [9 farklı özet]

== 8. Çözünürlükten bağımsızlık (480p ↔ 1080p) ==
  GEÇTİ  t=0.03 sn: 480p sonucu ≈ 1080p sonucunun küçültülmüşü, fark 0.68 < 2.0
  GEÇTİ  t=0.05 sn: 480p sonucu ≈ 1080p sonucunun küçültülmüşü, fark 0.61 < 2.0
  GEÇTİ  t=0.08 sn: 480p sonucu ≈ 1080p sonucunun küçültülmüşü, fark 0.64 < 2.0
    (ölçeksiz amplitude kaynak: 12 px 1080p'de, 5.33 px 480p'de)

== 9. Dayanıklılık: 300 kare + dispose güvenliği ==
  GEÇTİ  300 kare, aynı CompiledEffect'lerle, çökme yok
  GEÇTİ  Bellek 100. ve 300. karede ±50 MB içinde  [30 MB → 31 MB]
  GEÇTİ  40 derle/çiz/dispose döngüsü + çift dispose + sonraki efekt: çökme yok
  GEÇTİ  Efekt başladığı an (uEnv=0) çıktı = girdi

== 10. Hız ==
    854x480, 4 efekt aktif, 60 kare: ortalama 100.00 ms/kare (hedef < 33 ms)
  GEÇTİ  Hız ölçüldü (hedef < 33 ms/kare; aşılırsa yalnız raporlanır, hata sayılmaz)  [100.00 ms/kare — HEDEFİ AŞTI]
    tek başına shake: 30.32 ms/kare
    tek başına flash: 15.20 ms/kare
    tek başına rgbsplit: 28.26 ms/kare
    efektsiz (yalnız kopya): 1.32 ms/kare

Geçen: 73, kalan: 0 (19.1 sn)
TÜM KONTROLLER GEÇTİ
```
(Not: bu bloktaki "…" ve "(kısaltıldı)" işaretli yerler yalnız bu rapor için kısaltıldı; konsolda tam metin basılıyor. Sayısal satırlar `check.ps1` içindeki son çalıştırmayla aynıdır; hız satırları o çalıştırmadan.)

**sheet.png yolu:** `C:\Users\Gly\AppData\Local\Temp\EffectsSandbox\sheet.png` (kareler: `...\EffectsSandbox\darbe\frame_00.png` … `frame_15.png`, kaynak: `...\source.png`). Sandbox her çalıştırmada klasörü siler/yeniden üretir.

**Derleme:** `dotnet build MyProject.sln` → 0 Hata, 0 Uyarı (check.ps1 içinde). `check.ps1` çıkış kodu 0, "TUM KONTROLLER GECTI (2 sandbox)".

**git status --short:**
```
 M MyProject.BLL/UserService.cs
 M MyProject.UI/LoginForm.Designer.cs
 M MyProject.UI/LoginForm.cs
 M MyProject.UI/MyProject.UI.csproj
 M MyProject.sln
 M MyProject.slnx
 M _PLANLAMA/GOREVLER/G01_kayit_formu.md
 M _PLANLAMA/GOREVLER/G02_efekt_tablolari.md
 M _PLANLAMA/GOREVLER/G04_video_katmani.md
?? Database/CreateEffectTables.sql
?? MyProject.Effects/
?? MyProject.Entities/EffectDefinition.cs
?? MyProject.Entities/EffectPreset.cs
?? MyProject.Entities/Pack.cs
?? MyProject.Entities/PackItem.cs
?? MyProject.UI/RegisterForm.Designer.cs
?? MyProject.UI/RegisterForm.cs
?? MyProject.Video/
?? tools/
```
Benim değişikliklerim: `MyProject.Effects/`, `tools/` (içindeki `EffectsSandbox/`), `MyProject.sln`, `MyProject.slnx`, bu görev dosyası. `Database/CreateEffectTables.sql`, `MyProject.Entities/Effect*.cs|Pack*.cs`, `G02_...md` başka bir görevin (G02) çıktısı; `MyProject.Video/`, `tools/VideoSandbox`, G04 dosyası G04'ten; Login/Register/UserService G01'den.

**Sorunlar / tahminler:**
1. **HIZ HEDEFİ AŞILDI (≈ 100 ms/kare, hedef < 33).** 854x480'de tek efekt: shake ≈ 30 ms, rgbsplit ≈ 28 ms, flash ≈ 15 ms; zincirin bayt kopyası + boş geçiş ≈ 1,3 ms. Yani maliyet bizim C# kodunda değil, Skia'nın CPU (raster) üzerinde SkSL shader çalıştırmasında (~40–70 ns/piksel). Yapılanlar zaten doğru: tek builder, tampon yeniden kullanımı, kare başına yalnız shader Build/Dispose. Gerçek zamanlı 480p önizleme için seçenekler (karar başmühendisin): (a) önizlemeyi daha küçük çözünürlükte çizmek (ör. 640x360 ≈ %56 piksel), (b) ağır efektleri önizlemede yarı hızda çizmek / kareyi atlamak, (c) yatay şeritlere bölüp paralel çizmek — CLAUDE.md "Skia yalnız render iş parçacığında" dediği için yapmadım, (d) GPU (GRContext) arka ucu. Dışa aktarma (1080p) için yaklaşık 2,25× daha yavaş olur (4 efekt ≈ 225 ms/kare; 10 sn'lik 30 fps video ≈ 70 sn) — kabul edilebilir ama not düşüyorum. Makineye bağlı bir ölçüm; başka bilgisayarda farklı çıkabilir.
2. **Ek katı kurallar (prompt/doc'a ek, isteğe bağlı gevşetilebilir):** üst bilgide docs §3'te "zorunlu" yazan `name`, `category`, `description`, `blend`, `envelope` eksikse hata veriyorum (yalnız `code` değil); `@default`, `@min..@max` dışındaysa hata; bilinmeyen `@etiket` (ör. `@mn`) "@min mi demek istediniz" önerisiyle hata; renk parametresine `@min/@max/@unit` hata; iki kez tanımlı parametre hata. Gerekçe: G12 shader editörü ve yapay zekâ için sessizce yok sayılan yazım hatası en kötü sonuç.
3. **PresetValues.Parse istisna fırlatabilir** (prompt "hata" dedi ama imza `PresetValues` döndürüyor): geçersizse `EffectFormatException` (Errors listeli) atar; istisnasız eşdeğeri `PresetValues.TryParse` → `PresetParseResult {Success, Values, Errors}`. UI/Engine `TryParse`'ı tercih etmeli. Sıkıştırılan değer ve bilinmeyen alanlar da `Warnings`'e yazılır.
4. **CompiledEffect.Dispose yalnız builder'ı dispose eder** (efekti ayrıca dispose ETMEZ; builder onu da yok ediyor). 40 derle/dispose + çift Dispose testi çökmeden geçti. `Native` dispose sonrası null olur.
5. **Örnekleme:** `image` shader'ı prompttaki gibi `ToShader(Clamp, Clamp)` (varsayılan = en yakın komşu); çözünürlük testi 0,61–0,68 (başmühendis ölçümü ≈ 0,6 ile uyumlu). Alt piksel kaymalarında doğrusal örnekleme daha yumuşak olabilir; ölçüm yapmadan değiştirmedim.
6. `uSeed` `(float)Seed` olarak verilir: 2^24'ten büyük tohumlar float'ta yuvarlanır (belirlenimli kalır ama yakın tohumlar aynılaşabilir). Engine tohumları küçük (örn. < 1 000 000) üretmeli.
7. Hata satırı testi (b): Skia, 21. satırdaki tanımsız ad yüzünden sonraki satırlarda zincirleme hatalar da veriyor (24, 27, 28); hepsi doğru dosya satırlarına çevriliyor, Line == 21 mevcut.
8. Test görüntüsündeki "MathFX" yazısı kontak sayfasında etiketle çakışmasın diye etiketleri hücrenin sol ALT köşesine koydum.
9. `check.ps1` sırasında G02/G04 dosyaları çalışma ağacında vardı; çakışma/kilit sorunu yaşamadım.

**Ne öğrendik?**
Zarf neden motor tarafında: "ne zaman ve ne kadar güçlü" sorusu her efekt için aynıdır (vuruş, sönüm); bunu bir kez C#'ta hesaplayıp shader'a `uEnv` olarak verince shader yalnız "nasıl görünür" kısmını yazar ve `uEnv * uIntensity` ile çarpar; `uEnv = 0` iken görüntü kendiliğinden değişmez. Parametreler neden koddan okunur: kaydırıcı aralığı, varsayılan ve açıklama shader'ın yanında durduğu için dosya tek başına yeter, arayüz ve yapay zekâ aynı kaynaktan beslenir, ikisi birbirinden kopamaz. Ping-pong yüzey: zincirde bir efekt A'dan okuyup B'ye yazar, sonraki B'den okuyup A'ya; aynı yüzeye hem okuyup hem yazsak yarı güncellenmiş pikselleri okurduk. `image.eval` piksel koordinatı alır çünkü shader'a verilen görüntü doku değil, ekranla aynı boyutlu bir yüzeydir; `p` zaten piksel konumudur, kaydırmak için yalnız toplarız. Shake'te büyütme: kareyi kaydırınca bir kenarda boşluk açılır; görüntüyü tam kayma miktarı kadar büyütünce kenar hep dolu kalır. `@unit px` 1080p'ye göre ölçeklenir çünkü 12 piksellik sarsıntı 480p'de 1080p'dekinden 2,25 kat daha büyük görünürdü; kare yüksekliği/1080 ile çarpınca önizleme ve dışa aktarma aynı görünür (ölçümle: fark 0,6 ve ölçeksiz olsaydı ~15). Belirlenimlilik ve tohum: aynı girdi + ayar + zaman her seferinde aynı kareyi vermeli ki önizleme dışa aktarmayla, yarınki render bugünküyle birebir eşleşsin; bu yüzden rastgelelik `System.Random` ile değil, konum + kare + tohumdan türeyen `hash12` ile üretilir ve testte iki ayrı zincirin SHA-256 özetleri aynı çıkar.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · Karar: ✅ ONAY**

İncelenen: `EffectChain`, `CompiledEffect`, `EffectCompiler`, csproj'lar; shader dosyaları promptla **birebir aynı** (betikle karşılaştırıldı);
`System.Random` yok; `check.ps1` yeniden çalıştırıldı (73/73 ✅); `sheet.png`'ye bakıldı.
- ✅ Builder tuzağı doğru çözülmüş: efekt başına tek builder, `CompiledEffect.Dispose` yalnız builder'ı bırakıyor; önceki `image` shader'ı dispose.
- ✅ Yalnız bildirilen uniform'lar atanıyor; `@unit px` × (h/1080); Mix motor tarafında (SrcOver + alfa); ping-pong doğru (2/3/4 efekt).
- ✅ Prelude satır sayısı dosyadan, sonuna `
`; çoklu hata satırları dosya satırına çevriliyor.
- ✅ sheet.png hedeflerle uyumlu: 0,15'te sıcak flaş, 0,20–0,35 renk saçakları, 0,40 hafif sekmeli ikinci sarsıntı, 0,45+ sakin.
- ✅ Ek katı doğrulamalar (zorunlu üst bilgi alanları, `@mn` → "@min mi?") kabul: G12 ve yapay zekâ için doğru yön.
- **Hız:** worker 100 ms/kare ölçtü; başmühendis tekrarında **15 ms/kare** (4 efekt, 854x480; shake 4,3 / flash 2,4 / rgbsplit 4,5).
  Fark, dört worker'ın aynı anda derleme/ffmpeg çalıştırmasından. **Hedef karşılandı.** Ders: paralel görev varken hız ölçümü güvenilmez.
- G06 için notlar: `PresetValues.TryParse` kullanılsın; `EffectChain.Fps = FrameRate.Value`; tohumlar < 2^24 (float);
  `input.PeekPixels()` dönen `SKPixmap` dispose edilmiyor (küçük, finalizer'a kalıyor) → G06'da `using` ile düzeltilecek.
