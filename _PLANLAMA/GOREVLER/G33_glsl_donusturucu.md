# G33 · GLSL / ShaderToy / ISF → SkSL yarı otomatik dönüştürücü

| Alan | Değer |
|---|---|
| Dalga | M2-1 (G26…G34 paralel) |
| Bağımlılık | M1 ✅ |
| Boyut | orta-büyük |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
Önce C:\Proje\_PLANLAMA\GOREVLER\_M2_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G33'sün. Sonra oku: C:\Proje\docs\EFEKT_YAZMA.md (özellikle §3 üst bilgi, §5 parametreler, §8 GLSL çeviri tablosu — §8'e DOKUNMA, G28'in dosyası),
MyProject.Effects\EffectDescriptor.cs, EffectCompiler.cs, MyProject.UI\Effects\ShaderEditorForm.cs, tools\ShaderUiSandbox\Program.cs.

## Görev
İnternetteki binlerce efekt GLSL ile yazılmış (ShaderToy, ISF, gl-transitions). Kullanıcı birini yapıştırsın, uygulama onu bizim tek dosya .sksl biçimine
çevirsin; çeviremediğini satır numarasıyla söylesin. "Yarı otomatik": %100 hedef değil; yaygın tek geçişli efektler derlenir hâle gelsin, gerisi açık uyarı.

### 1) MyProject.Effects\Glsl\GlslConverter.cs (+ gerekirse aynı klasörde yardımcılar; DB/UI bilmez)
`GlslConversionResult Convert(string source, GlslConvertOptions opt)` → { string Sksl, List<GlslWarning> Warnings (satır, mesaj, ipucu), string DetectedDialect
("shadertoy" | "isf" | "glsl") }. Sonra EffectCompiler ile derleme sonucunu da ekle (Compiled: bool, derleme hataları dönüştürülmüş dosyanın satırıyla).
- Belirteç (token) düzeyinde çalış: yorumları ve dizgeleri koru, tanımlayıcıyı kelime sınırıyla değiştir (`vec2` → `float2`; `myvec2` değişmez). Regex ile kaba
  metin değiştirme yok — küçük bir sözcük ayırıcı (lexer) yaz.
- Dönüşümler: vec/ivec/bvec/mat → float/int/bool/floatNxN; `mainImage(out vec4 fragColor, in vec2 fragCoord)` → `half4 main(float2 p)` (fragColor yerel değişken,
  sonda `return half4(fragColor);`); fragCoord → `float2(p.x, uResolution.y - p.y)` (ShaderToy'da y yukarı!); iResolution → `float3(uResolution, 1)` (`.xy` erişimi
  çalışsın); iTime → uTime; iFrame → uFrame; iMouse → `float4(0)` + uyarı; texture/texture2D(iChannel0, uv) → `image.eval(uv * uResolution)` (y çevirmesi
  dahil: uv ShaderToy'da y yukarı → `float2(uv.x, 1-uv.y)`); iChannel1..3 → uyarı ("tek girdi destekleniyor"); `mod`, `fract`, `mix`, `smoothstep` aynı; `atan(y,x)`
  aynı; `texelFetch`, `dFdx/dFdy/fwidth`, `discard`, global değişken atama, sabit olmayan döngü sınırı, `#define` makro fonksiyonları → uyarı + mümkünse basit
  `#define AD sayı` → `const float AD = sayı;`. `precision …;` ve `#version` satırları silinir.
- ISF: başta `/*{ JSON }*/` → INPUTS: float → `uniform float ad; // @label "LABEL" @min MIN @max MAX @default DEF`, color → `uniform half3 ad; // @color @default #hex`,
  bool → float 0/1, image → uyarı; IMG_NORM_PIXEL(inputImage, uv) / IMG_PIXEL / IMG_THIS_PIXEL → image.eval; TIME → uTime; RENDERSIZE → uResolution;
  isf_FragNormCoord → p / uResolution (y çevirmeli).
- ShaderToy uniform'u olmayan kullanıcı sabitleri için parametre önerisi YAPMA (kapsam dışı); yalnız ISF INPUTS parametre olur.
- Üretilen dosya başında geçerli üst bilgi JSON: code (opt.Code ya da "converted"), name, category "Genel", blend "normal", varsayılan zarf (attack 30, hold 400,
  decay 300, smooth), "source" ve "license" alanları opt'tan (boşsa "bilinmiyor" + uyarı: ShaderToy varsayılan lisansı CC BY-NC-SA 3.0). Çıktı efekti zarf
  kullanmaz; dönüştürücü son satırda `return mix(image.eval(p), sonuç, uEnv·uIntensity)` sarmalayıcısı ekler ki uEnv=0'da kare değişmesin — bu sarmalayıcıyı
  ayrı bir `effectMain` fonksiyonuyla yap ve yorumla.
- Hata/uyarı metinleri Türkçe, makinece okunur: satır (girdinin satırı), ne, ipucu.

### 2) Arayüz (MyProject.UI\Effects\ — EffectTemplates.cs hariç, o G28'in)
- ShaderEditorForm'a "GLSL'den dönüştür…" (Ghost/Secondary RoundButton). Açılan kit penceresi (GlslImportForm): solda yapıştırma kutusu (kit CodeEditorBox), sağda
  dönüştürülmüş SkSL önizlemesi + uyarı listesi (satıra tıklayınca soldaki satır seçilir), kaynak URL ve lisans kutuları, "Editöre aktar" (Primary). Aktarınca
  ShaderEditorForm'un kod kutusu dolar ve derleme tetiklenir. UiTheme + kit kuralları (CLAUDE.md "Arayüz").

### 3) Testler (tools\ShaderUiSandbox — sen sahibisin)
- 8 örnek girdi (HEPSİNİ KENDİN YAZ; internetten kopyalama — telif): ShaderToy renk döngüsü (iTime), ShaderToy UV dalgası (texture(iChannel0, uv)), ShaderToy
  vinyet (fragCoord/iResolution), ISF parlaklık (INPUTS float + color), ISF bükme (IMG_NORM_PIXEL), `#define PI 3.14159` kullanan, `iMouse` kullanan (uyarı + derlenir),
  `texelFetch` kullanan (uyarı). İlk 6'sı DERLENİR; 2 uyarılı olan uyarı satırı doğru.
- Davranış: ShaderToy UV dalgası dönüşümü genlik 0'da girdiyi bayt bayt verir (y çevirmesi doğru mu — ters çevrilmiş görüntü KALDI); uEnv=0'da çıktı = girdi.
- Lexer: yorum içindeki `vec2` ve `"vec2"` değişmez; `myvec2` değişmez.
- GlslImportForm iki temada screen_*.png (tools\Shared\ScreenCapture).
- docs\GLSL_DONUSTURME.md (yeni): neler otomatik, neler uyarı, örnek önce/sonra, lisans notu. (EFEKT_YAZMA §8'e bağlantıyı BM ekleyecek.)

## Bitti sayılır
- [ ] check.ps1 çıkış 0 (paralel sahte KALDI'ları ayır); ShaderUiSandbox'ın eski kontrolleri de geçiyor
- [ ] 8 örnekten 6'sı derleniyor, y yönü testi GEÇTİ
- [ ] Dönüştürülmüş bir efekt editörde kaydedilince kütüphanede görünüyor (mevcut Kaydet yolu; testte ya da elle — raporda nasıl doğruladığını yaz)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur (değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, sorunlar, tahminler, BM'den istekler) ve
öğrenciye 3–6 cümle "Ne öğrendik?": GLSL ile SkSL farkı (fragCoord y yönü, image.eval), neden regex değil lexer.
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- y çevirmesi iki yerde (fragCoord ve texture uv) tutarlı mı? Test ters görüntüyü yakalıyor mu?
- Örnek shader'lar gerçekten kendi yazdığı mı (telif)?
- EFEKT_YAZMA §8'e docs\GLSL_DONUSTURME.md bağlantısını BM ekleyecek.

---

## WORKER RAPORU
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ

⏸ RAFA (öğrenci kararı, 2026-10-24): kullanım sınırında durduruldu; MyProject.Effects\Glsl\ (lexer + dönüştürücü, ~1500 satır) ağaçta ama commit'e GİRMEDİ, arayüz ve testler yok. Devam edilecekse aynı oturuma "kaldığın yerden devam" mesajı.
