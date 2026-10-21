# G05 · Efekt motoru (`MyProject.Effects`) + 3 yerleşik efekt + EffectsSandbox

| Alan | Değer |
|---|---|
| Dalga | 1 (bağımsız) |
| Bağımlılık | — |
| Boyut | orta–büyük |
| Durum | 📝 prompt hazır |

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
+ bir JSON şema (parametreler, zarf, karışım). Efekt başına ayrı C# sınıfı YAZILMAZ; motor geneldir.
Bu katman veritabanını ve ffmpeg'i BİLMEZ; girdi/çıktı SKBitmap veya ham BGRA bayt dizisidir.

Temel fikir "dalga × zarf": Zarf (envelope) efektin "ne zaman ve ne kadar güçlü" olduğunu söyleyen 0..1 eğridir;
motor C#'ta hesaplar ve shader'a uEnv olarak verir. Shader yalnızca uEnv ile çarpar, zamanı dert etmez.

## Oluşturulacak proje: C:\Proje\MyProject.Effects\MyProject.Effects.csproj
- net48 class library, SDK tarzı. NuGet: SkiaSharp 3.116.1, Newtonsoft.Json 13.0.3. Proje referansı YOK.
- BuiltIn\*.sksl ve BuiltIn\*.json gömülü kaynak (<EmbeddedResource Include="BuiltIn\**\*" />).
- dotnet sln MyProject.sln add ... ve dotnet sln MyProject.slnx add ... ile iki çözüme de ekle.

### Motorun her efekte verdiği standart uniform'lar (isimler SABİT)
  image        shader   girdi kare (önceki efektin çıktısı); shader içinde image.eval(p), p piksel koordinatı
  uResolution  float2   kare boyutu (px)
  uTime        float    efektin YEREL zamanı (sn), efekt başlayınca 0
  uDuration    float    efektin toplam süresi (sn) = zarf toplamı
  uProgress    float    uTime / uDuration (0..1)
  uEnv         float    zarf değeri 0..1
  uIntensity   float    şiddet çarpanı (varsayılan 1)
  + şemadaki her parametre: uniform float <name>;
KRİTİK: Skia, shader'da DECLARE EDİLMEMİŞ bir uniform'u builder'a vermeye izin vermez. Yalnızca
SKRuntimeEffect.Uniforms listesinde (string isim listesi) bulunan isimleri ata. Kullanılmayan uniform'lar shader'da yoksa atlanır.
(Başmühendis doğruladı: SkiaSharp 3.116.1'de effect.Uniforms ve effect.Children isim listeleri döner.)

### Şema JSON biçimi (BuiltIn\<code>.json)
{
  "code": "shake", "name": "Sarsıntı", "category": "Darbe", "blend": "normal",
  "description": "Görüntüyü sönümlü bir titreşimle sarsar; darbe ve patlama anları için.",
  "params": [ { "name": "amplitude", "label": "Genlik (px)", "type": "float", "min": 0, "max": 80, "default": 12,
                "description": "Tepe anındaki en büyük kayma, piksel." } ],
  "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" }
}
- type şimdilik yalnızca "float". blend şimdilik yalnızca "normal" (ileride "add"/"screen" gelecek; bilinmeyen değerde hata ver).
- "description" alanları (efekt ve parametre) zorunlu değil ama yerleşik efektlerde DOLU olmalı: ileride yapay zekâ/araçlar
  efektleri bu açıklamalardan tanıyacak. EffectSchema ve EffectParam'a Description özelliği ekle, ToJson geri yazsın.

### Preset değerleri JSON biçimi (veritabanında saklanacak, bu katman yalnızca ayrıştırır/üretir)
{ "params": { "amplitude": 20, "frequency": 10 }, "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 500, "curve": "exp" } }
- Eksik parametre → şemadaki default. Fazla parametre → yok sayılır. Değerler min..max aralığına sıkıştırılır (clamp).
- envelope yoksa şemanın zarfı kullanılır.

### Sınıflar (isimler bağlayıcı; iç ayrıntılar senin)
- EffectParam { Name, Label, Type, Min, Max, Default, Description }
- EnvelopeSpec { int AttackMs, HoldMs, DecayMs; string Curve; int TotalMs; double Evaluate(double tMs); EnvelopeSpec Clone() }
- EffectSchema { Code, Name, Category, Blend, Description, List<EffectParam> Params, EnvelopeSpec Envelope;
                 static EffectSchema Parse(string json); string ToJson() }  — bozuk JSON'da anlaşılır Türkçe mesajlı FormatException
- PresetValues { Dictionary<string,float> Params; EnvelopeSpec Envelope;
                 static PresetValues FromSchemaDefaults(EffectSchema s); static PresetValues Parse(string json, EffectSchema s); string ToJson() }
- CompiledEffect : IDisposable { SKRuntimeEffect Native; IReadOnlyList<string> UniformNames;
                 static CompileResult Compile(string sksl) }   CompileResult { bool Success; CompiledEffect Effect; string Error }
  Derleme hatası metni (SKRuntimeEffect.CreateShader(..., out errors)) aynen Error'a konur — ileride kullanıcının kendi shader
  editöründe satır hatası olarak gösterilecek.
- EffectInstance { CompiledEffect Effect; EffectSchema Schema; PresetValues Values; double StartSeconds; float Intensity = 1;
                 bool IsActiveAt(double timeSeconds) }   aktif: 0 <= (t - Start)*1000 < Envelope.TotalMs
- EffectChain : IDisposable { List<EffectInstance> Items;
                 void Render(SKBitmap source, SKBitmap destination, double timeSeconds);
                 void Render(byte[] bgraIn, byte[] bgraOut, int width, int height, double timeSeconds); }
  - O anda aktif efektleri Items SIRASIYLA uygula: kare → efekt1 → ara yüzey → efekt2 → ... (ping-pong iki ara SKBitmap,
    boyut değişirse yeniden oluştur). Aktif efekt yoksa kaynağı hedefe kopyala.
  - Bayt dizili sürüm: BGRA8888, Premul (kareler opak). Marshal.Copy ile SKBitmap'e/bitmap'ten kopyala.
  - Her efekt için SKRuntimeShaderBuilder; image çocuğu = önceki yüzeyin SKImage'ı .ToShader(Clamp, Clamp); hedefe tek DrawRect.
- BuiltInEffects (static) { IReadOnlyList<BuiltInEffect> LoadAll(); }   BuiltInEffect { Code, Sksl, SchemaJson, EffectSchema Schema }
  Gömülü kaynaklardan .sksl/.json çiftlerini okur (UTF-8).

### Zarf (EnvelopeSpec.Evaluate) — formül BAĞLAYICI
  A = AttackMs, H = HoldMs, D = DecayMs, t = ms
  t < 0 veya t >= A+H+D           → 0
  t < A  (A > 0):  x = t/A;  env = 1 - (1-x)^2          (hızlı yükselen "ease-out": vuruş hissi)
  t < A+H:         env = 1
  aksi:            x = (t-A-H)/D
     "exp":    env = (e^(-ln(100)·x) - 0.01) / 0.99   (üstel sönüm; x=1'de tam 0'a iner — ani kesilme olmaz)
     "linear": env = 1 - x
     "smooth": env = 1 - x²(3 - 2x)                  (smoothstep tersi: yumuşak başlar, yumuşak biter)
  Bilinmeyen curve → "exp".
  Neden tepe 0 ms'de değil: gerçek darbelerde tepe 1–2 kare sonra gelir (33–67 ms); anında tepe yapay hissettirir.

### Yerleşik efektler — bu shader metinlerini AYNEN kullan (başmühendis derleyip render ederek doğruladı)
Aşağıdaki JSON'lara efekt ve her parametre için kısa Türkçe "description" ekle (shader yorumlarından türet; 1 cümle).

BuiltIn\shake.sksl
---
// Shake (sarsıntı): görüntüyü zarfla sönen bir titreşimle kaydırır.
// Görsel: tepe anında görüntü 'amplitude' piksel kadar sağa-sola/yukarı-aşağı titrer, uEnv düştükçe durulur.
uniform shader image;
uniform float2 uResolution;
uniform float uTime;       // efektin yerel zamanı (sn)
uniform float uEnv;        // zarf 0..1 (motor hesaplar)
uniform float uIntensity;  // genel şiddet çarpanı
uniform float amplitude;   // piksel
uniform float frequency;   // Hz (saniyedeki salınım)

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
  "params": [
    { "name": "amplitude", "label": "Genlik (px)",  "type": "float", "min": 0, "max": 80, "default": 12 },
    { "name": "frequency", "label": "Frekans (Hz)", "type": "float", "min": 1, "max": 40, "default": 14 } ],
  "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" } }

BuiltIn\flash.sksl
---
// Flash (parlama): görüntüyü flaş rengine doğru karıştırır.
// Görsel: tepe anında ekran 'strength' oranında beyaza (warmth>0 ise sıcak sarıya) yaklaşır, uEnv ile söner.
uniform shader image;
uniform float uEnv;
uniform float uIntensity;
uniform float strength;    // 0..1, tepe anındaki karışım oranı
uniform float warmth;      // 0 = saf beyaz, 1 = sıcak (#FFF2C0)

half4 main(float2 p) {
    half4 c = image.eval(p);
    half3 flashCol = mix(half3(1.0, 1.0, 1.0), half3(1.0, 0.949, 0.753), half(warmth));
    float k = clamp(strength * uEnv * uIntensity, 0.0, 1.0);
    c.rgb = mix(c.rgb, flashCol, half(k));
    return c;
}
---
BuiltIn\flash.json
{ "code": "flash", "name": "Flaş", "category": "Darbe", "blend": "normal",
  "params": [
    { "name": "strength", "label": "Güç",    "type": "float", "min": 0, "max": 1, "default": 0.85 },
    { "name": "warmth",   "label": "Sıcaklık", "type": "float", "min": 0, "max": 1, "default": 0.3 } ],
  "envelope": { "attackMs": 33, "holdMs": 0, "decayMs": 250, "curve": "exp" } }

BuiltIn\rgbsplit.sksl
---
// RGB kayma (kromatik sapma): kırmızı ve mavi kanalı zıt yönlere kaydırır.
// Görsel: kenarlarda kırmızı/camgöbeği saçaklar; tepe anında 'shift' piksel, uEnv ile toparlanır.
uniform shader image;
uniform float uEnv;
uniform float uIntensity;
uniform float shift;       // piksel
uniform float angle;       // derece; 0 = yatay kayma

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
  "params": [
    { "name": "shift", "label": "Kayma (px)", "type": "float", "min": 0, "max": 60,  "default": 10 },
    { "name": "angle", "label": "Açı (°)",    "type": "float", "min": 0, "max": 360, "default": 0 } ],
  "envelope": { "attackMs": 40, "holdMs": 60, "decayMs": 350, "curve": "smooth" } }

## Oluşturulacak proje: C:\Proje\tools\EffectsSandbox\EffectsSandbox.csproj
- net48 konsol, PlatformTarget x64, MyProject.Effects'e ProjectReference. İki çözüme de ekle.
- Argüman olarak isteğe bağlı bir PNG yolu alır; yoksa 854x480 test görüntüsünü kendisi çizer:
  koyu lacivert→mor dikey gradyan, 40 px'lik yarı saydam açık gri dama deseni, ortada turuncu (#FFA500) daire (r=90),
  sol üstte beyaz "MathFX" yazısı. (Keskin kenarlar efektleri görünür kılsın diye.)
- Çıktı klasörü: %TEMP%\EffectsSandbox (her çalıştırmada temizle).
- Yaptıkları (sonuçları konsola yaz):
  1. BuiltInEffects.LoadAll → her efekt için derleme sonucu ve uniform listesi.
  2. Zarf tablosu: shake zarfı (40/0/300 exp) için t = 0, 20, 40, 190, 339, 340 ms değerleri.
     Beklenen: 0 / 0.75 / 1 / 0.0909 (±0.001) / ~0 (<0.002) / 0.
     "linear" ve "smooth" için x = 0.5 noktasında 0.5 beklenir. Kontrol et, GEÇTİ/KALDI yaz.
  3. "Darbe" zinciri kur: shake @0.10 sn, flash @0.10 sn, rgbsplit @0.10 sn, shake @0.35 sn (Intensity 0.6, amplitude 20).
     t = 0.00, 0.05, ..., 0.75 sn (16 kare) render et; her kareyi frame_XX.png kaydet ve 4x4 kontak sayfası sheet.png üret
     (her hücre 1/4 boyut, üstüne küçük "t=0.15" etiketi).
  4. Belirlenimlilik: aynı zinciri İKİ AYRI EffectChain örneğiyle sıfırdan kurup 16 kareyi render et; tüm çıktı baytlarının
     SHA-256 özetleri aynı olmalı. Özetleri yaz, GEÇTİ/KALDI.
  5. Hız: 854x480'de 4 efekt aktifken (t=0.12) 60 kare render, ortalama ms/kare.
  6. Hatalı shader testi: CompiledEffect.Compile("half4 main(float2 p) { return undefinedVar; }") → Success=false ve hata metni boş değil.
  Sonunda "TÜM KONTROLLER GEÇTİ" ya da kalanlar; çıkış kodu 0/1.

## DOKUNMA
- Mevcut projeler (Entities, Helpers, DAL, BLL, UI) — referans ekleme, değiştirme
- C:\Proje\_PLANLAMA içinde yalnızca bu dosyanın (GOREVLER\G05_efekt_motoru.md) "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Hedef değerler
- Zarf değerleri yukarıdaki tablo (±0.001)
- sheet.png'de: t=0.00 ve 0.05 karelerinde efekt YOK (orijinal görüntü); t=0.10'dan sonra 0.15 civarında en güçlü
  (beyazımsı flaş, renk saçakları, kayma); t=0.40 civarında ikinci, daha hafif sarsıntı; t=0.75'te tamamen sakin
- Hız 854x480, 4 efekt: < 33 ms/kare (canlı önizleme için). Değilse raporla, hata sayılmaz.

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata (başka bir görev aynı anda derliyorsa "dosya kullanımda" hatasında biraz bekleyip tekrar dene)
- [ ] EffectsSandbox: "TÜM KONTROLLER GEÇTİ", çıkış kodu 0
- [ ] sheet.png'yi açıp (görüntü okuyabiliyorsan) hedef değerlerdeki gözlemleri doğruladın; okuyamıyorsan raporda belirt
- [ ] Yeni projeler iki çözüm dosyasında da var
- [ ] Shader dosyaları prompttaki metinle aynı (değiştirdiysen nedenini raporla)

## Bitince
C:\Proje\_PLANLAMA\GOREVLER\G05_efekt_motoru.md dosyasının en altındaki "WORKER RAPORU" bölümünü doldur:
değişen/eklenen dosyalar, "Bitti sayılır" ✅/❌, EffectsSandbox konsol çıktısının tamamı, sheet.png'nin tam yolu,
derleme özeti, `git status --short`, sorunlar/tahminler, ve öğrenciye 4–8 cümlelik "Ne öğrendik?"
(zarf neden motor tarafında, ping-pong yüzey nedir, image.eval neden piksel koordinatı alır, shake'te neden büyütme var,
belirlenimlilik neden önemli).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: yalnız bildirilen uniform'lar atanıyor mu; SKImage/SKShader/SKPaint dispose ediliyor mu (sızıntı → uzun export'ta bellek);
  ping-pong boyut değişimi; Premul; Newtonsoft InvariantCulture (float ayrıştırma JSON'da sorun değil ama ToString'lerde dikkat).
- sheet.png'yi kendim de açıp bakacağım (Read ile görüntü).
- G03 `BuiltInEffects.LoadAll` ile DB senkronlayacak; G06 `EffectChain.Render(byte[]...)` ile FrameReader'ı bağlayacak.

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
