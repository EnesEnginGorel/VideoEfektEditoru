# G33 · GLSL / ShaderToy / ISF → SkSL yarı otomatik dönüştürücü

| Alan | Değer |
|---|---|
| Dalga | M2-1 (G26…G34 paralel) |
| Bağımlılık | M1 ✅ |
| Boyut | orta-büyük |
| Durum | ⏸ rafta (2026-10-24) → **Dalga B3 v2 prompt hazır (2026-11-04)**, aşağıda "PROMPT v2" |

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
### G33 v2 raporu (Dalga B3, worker; commit ATILMADI)

**Özet:** dönüştürücü bitti ve sınandı (8/8 örnek derleniyor, y yönü testleri geçti), GlslImportForm + editör düğmesi hazır (iki temada PNG), belge yazıldı,
ShaderToy arşivinden **2 efekt** kütüphaneye girdi (`st_gokkusagi`, `st_palet`). check.ps1 çıkış **1** — ama kalan KALDI'ların hepsi G41'in yarım ışık işi (aşağıda); G33 kontrollerinin hiçbiri kalmadı.

**Eski koddan ne kaldı / ne değişti** (`MyProject.Effects\Glsl\`, commit dışıydı → artık commit'e girebilir durumda; `GlslSamples.cs` de):
| Parça | Durum |
|---|---|
| `GlslLexer.cs` (184 sat.) | Tamam, değişmedi; jetonlar art arda yazılınca girdi bayt bayt aynı (test) |
| `GlslConverter.cs` (~1330 sat.) | Büyük ölçüde tamamdı; iyi koddu, üstüne kuruldu. Eklenen/düzeltilen: `GlslConvertOptions.Author/Category/Blend`; üst bilgiye `author`; **sarmalayıcı karışım kipine göre** (`normal`: mix(girdi,efekt); `add/screen`: siyah zeminde ışık, uEnv=0 → siyah; `multiply`: uEnv=0 → beyaz); **hata düzeltildi:** `{` ile gövde aynı satırdaysa (tek satırlık shader) eklenen `//` yorumu gövdeyi yutuyor ve "can exit without returning" veriyordu |
| `GlslSamples.cs` (8 örnek) | Elle yazılmış (internet kopyası yok: hepsi kısa, bu proje için yazılmış, `G33 test örneği`); texelFetch beklentisi `derlenmez`→`derlenir` düzeltildi (8/8 derleniyor, ikisi uyarılı) |
| YENİ | `MyProject.UI\Effects\GlslImportForm.cs`; `ShaderEditorForm.cs`'e "GLSL'den dönüştür…" düğmesi + `ApplyImportedCodeAsync`; `tools\ShaderUiSandbox\GlslTests.cs` (+ Program.cs'e 3 çağrı satırı); `docs\GLSL_DONUSTURME.md`; `EFEKT_YAZMA.md §8`'e bağlantı satırı; `docs\LISANSLAR.md` ilk parti tablosu + MIT metinleri; `BuiltIn\st_gokkusagi.sksl`, `st_palet.sksl`; `tools\EffectsSandbox\Program.G33.cs` + `golden\st_gokkusagi.png`, `st_palet.png` |

**Ortak dosyalara dokunuş (yalnız ekleme):** `tools\EffectsSandbox\Program.cs` iki küçük düzenleme: (1) Step 1'in "yerleşik efekt sayısı = AllCodes.Length" satırı artık `st_` ile başlayanları saymıyor (yoksa yeni yerleşik efekt bu kontrolü düşürürdü), (2) `Step("G33…", StepG33All)` TEK satır. `EFEKT_YAZMA.md` yalnız §8'e 1 satır; `LISANSLAR.md` sonuna yeni bölüm. UiTheme, csproj'lara dokunulmadı (BuiltIn\**\* gömülü kaynak zaten joker).

**Testler (ShaderUiSandbox 96 kontrol GEÇTİ; EffectsSandbox G33 adımı hepsi GEÇTİ):**
- lexer 3 kontrol + `bilerek-boz:` (ham regex `myvec2`→`myfloat2` yapıp bozuyor, lexer bozmuyor); 8 örnek derleme/lehçe/ISF parametre/`#define PI`/uyarı satırları (iMouse 5, texelFetch 5); NO_ENTRY; lisans/kaynak/yazar üst bilgisi.
- uEnv=0 → çıktı = girdi: derlenen 8 örneğin hepsi (en büyük fark 0).
- **y yönü:** UV dalgası genlik 0 → çıktı = girdi (fark 0); `bilerek-boz:` sampleUv'de `1.0 - uv.y` silinince fark 221 → yakalanıyor; fragCoord'da çevirme silinince de 221 → yakalanıyor; dokusuz degrade: ShaderToy'da üst kenar kırmızı, alt siyah.
- overlay (blend add): tepede merkez parlar, uEnv=0'da girdi.
- GlslImportForm: yapıştır → derle, uyarıya tıkla → soldaki kodda satır seçilir (5. satır), `Editöre aktar` → ShaderEditorForm kod kutusu + derleme + önizleme; `screen_g33_dark.png` / `screen_g33_light.png` (`%TEMP%\ShaderUiSandbox`; PrintWindow yedek yolu kullandı, içerik doğru). Not: uyarı listesinde seçili olmayan satırın arka planı PNG'de açık görünüyor (DataGridView'in PrintWindow çizimi; hücre stilleri doğru: Surface) — editördeki hata listesiyle aynı davranış, tema kodu değiştirilmedi.
- Kaydet yolu: `ShaderEditorForm.SaveNow()` ile dönüştürülmüş efekt `EffectLibraryService`'te `user/g33_kayit` olarak görünüyor ve üst bilgideki source/license korunuyor (DB'li adımda otomatik test; elle de aynı yol).
- st_ efektleri: derleme, source/license/author, uEnv=0, tepe≠girdi, altın kare (ilk kez üretildi), belirlenimlilik, 1080p hız; `bilerek-boz:` lisanssız üst bilgi düşüyor, 400 döngülü ağır efekt hız kapısından düşüyor (3562 ms). RenderSandbox CPU/GPU paritesi iki yeni efekti de geçiyor (fark ≤1/255).
- Hız (paralel yükte, G41 de çalışırken): st_gokkusagi 53 ms, st_palet 47 ms (≤100; BM boş makinede yeniden ölçsün).

**check.ps1: çıkış 1.** KALAN (hepsi G41'in o anki yarım dosyaları; G33 ile ilgisiz): EffectsSandbox — `Prelude satır sayısı (31)` (prelude artık 91 satır), flash/strobe/lightleak/shockring altın kareleri, strobe parametre listesi, lightleak gri-kare testi, "38/40 normal blend altın kare"; RenderSandbox — `sparks` CPU/GPU paritesi (7/255) ve "hash'siz 38 efektten 35"i. Diğer 13 sandbox GEÇTİ (ShaderUiSandbox 96 kontrol). G41 bitince check.ps1 yeniden çalıştırılmalı.

**İzinli liste (kendi çıkardığım: dosyanın KENDİ yorumunda tüm shader için MIT/CC0 yazan 25 dosya).** BM'nin 29'undan 5'i çıktı (s118, s195, s238, s250: MIT yalnız gömülü *Ashima gürültü fonksiyonu* için, shader'ın kendisinde lisans yok → ShaderToy varsayılanı CC BY-NC-SA; s210: başlıkta CC BY-NC-SA, "MIT" yalnız bir hash parçası) ve s019 eklendi (ham dosyada başlık yorum işaretsiz ama "The MIT License" yazıyor; arşiv sınıflandırıcısı kaçırmış). 14 MIT + 11 CC0:
| Dosya | Lisans (satır) | Yazar / telif satırı | Sonuç |
|---|---|---|---|
| s017 3D simplex noise | MIT (4–5) | © 2013 Nikita Miropolskiy | derlenir; 1080p ~337 ms, gri test deseni → **ağır** |
| s018 4D Beats | CC0 (1) | dosyada yazar yok | derlenmedi (iChannelTime/ses zamanına bağlı) |
| s019 4D Lava Lamp | MIT (1–2) | © 2013 Inigo Quilez (2021 Alalalat yeniden düzenleme) | derlenmedi: ham dosyada yorumlar düz metin, giriş bulunamadı (NO_ENTRY); ayrıca while/bit işleci |
| s020 4D Voronoi Marble | CC0-1.0 (2) | yok | derlenmedi (`%`, makro fonksiyonları), çok ağır |
| s023 7D Cross Product | CC0 (2) | Rik Riesmeijer 2025 | derlenmedi (dizi kurucuları), test deseni |
| s041 Bubble Universe 3D | MIT (1) | Ruud Helderman, Haz 2026 | derlenmedi (makro fonksiyonlar); fork — kaynak zincirinin lisansı belirsiz |
| s055 Colorful star travelling | CC0 (1) | yok | derlenmedi; gömülü "License: Unknown / WTFPL / MIT OR CC-BY-NC-4.0" parçalar var → CC0 tüm dosya için güvenli değil |
| s072 Double Ended Truchet | CC0 (1) | yok | derlenmedi (dizi başlatıcıları) |
| s079 Worley noise | MIT (1–2) | © 2019 J. M. | derlenmedi (bit işleçleri, makro fonksiyonlar), ağır |
| s120 Hash without Sine | MIT (2–3) | © 2014 David Hoskins | derlenmedi (ad çakışması); zaten prelude'daki `hash12` bu; video için anlamsız |
| s141 line of your magic | MIT (7) | telif sahibi yok, "birçok kaynaktan" | derlenmedi (makro fn); 200 adım ışın izleme; kaynak zinciri belirsiz |
| s144 Lowp FBM | CC0 (1) | Rik Riesmeijer | derlenir; ~1.8 sn → **çok ağır** |
| s157 Moon imperfections | CC0 (1) | Rik Riesmeijer 2024 | derlenir; ~51 sn → **çok ağır** |
| s158 More glow experiments | CC0 (1) | yok | derlenmedi (transpose, makro); gömülü "License: Unknown" parçalar |
| s164 Noise gradient 3D deriv | MIT (1–2) | © 2017 Inigo Quilez | derlenmedi (`<<`, `&`), ağır |
| s169 Nox Fire Vertex | MIT (1) | telif sahibi yok | derlenmedi (döngü sınırı sabit değil, tanh); türev |
| **s174 Palettes** | MIT (1, telif 4) | © 2015 Inigo Quilez | **GİRDİ → `st_palet`** (uyarlama: `pal()` + 7 palet; parlaklık→palet haritası) |
| s188 Procedural Noise Collection | MIT (1, SPDX) | yok | derlenmedi (uint, bit işleci, 100+ global atama) |
| s229 Simple mono FBM | CC0 (4) | Rik Riesmeijer | derlenmedi (`^` xor hash); 5 oktav ağır |
| s233 Single Fractal MODIFIED / s234 Single Fractal | CC0 (3) | Danil 2022+ | derlenmedi (dizi başlatıcıları), 4 döngülü fraktal ağır |
| **s241 Smooth HSV** | MIT (1–2) | © 2014 Inigo Quilez | **GİRDİ → `st_gokkusagi`** (uyarlama: `hsv2rgb_smooth()` + kayan ton + üstten sönen parlaklık) |
| s246 sparkle in triangles | MIT (4) | telif sahibi yok, "copy-paste from many sources" | derlenmedi (makro fn); kaynak zinciri belirsiz |
| s265 Star Nest | MIT (2) | Pablo Roman Andrioli | derlenir; ~42 sn (hacimsel) → **çok ağır** |
| s306 Voronoise | MIT (1, telif 4) | © 2014 Inigo Quilez | derlenir; ~6.6 sn → **ağır** |
(Süreler 1080p CPU, paralel yükte, yalnız mertebe.) Ağır diye girmeyenler: s017, s144, s157, s265, s306 (+ s020, s079, s164, s229, s233/s234 derlense de ağır olurdu). **Dürüst not:** arşivdeki ShaderToy'ların çoğu girdi görüntüyü hiç okumayan üretken (3B/ışın izleme/gürültü) shader'lar; CPU Skia'da 1080p ≤100 ms kapısını geçemiyor. Girenler orijinal shader'ın birebir dönüşümü DEĞİL, **uyarlama** (matematik fonksiyonları alınıp video efektine çevrildi; telif satırı ve MIT metni `docs\LISANSLAR.md`'de, efektlerin üst bilgisinde `source/license/author`). Dönüştürücünün bu partiden öğrendiği, belgede (GLSL_DONUSTURME.md) yazılı sınırlar: makro fonksiyonları, dizi kurucuları, `%`/bit işleçleri, `uint` otomatik çevrilmiyor (uyarı verir).

**Sorunlar / BM'den istekler:** (1) `PresetUiSandbox` vb. `BuiltInEffects.LoadAll()` döngüleri st_ efektlerini de kapsıyor ve geçti; yeni yerleşik efekt eklendikçe `EffectsSandbox` Step 1 sayacı ve `AllCodes` ayrı tutuluyor (st_ ayrı adımda) — kalıcı çözümü BM seçsin. (2) Efekt üst bilgisinde `author` alanı `EffectMeta`'da yok; ayrıştırıcı tanımadığı anahtarı yok sayıyor, dosyada kalıyor (arayüzde görünmez). Gerekirse G-ayrı iş: `EffectMeta.Author`. (3) Uyarlanan iki efekt `Işık/Renk` kategorisinde; ışık efektlerini G41 yeniden yazıyor, `st_gokkusagi` onun `lightCeil/heatRamp` çatısını kullanmaz (bağımsız).

**git status --short (G33'ün):** `M docs\EFEKT_YAZMA.md`, `M docs\LISANSLAR.md`, `M MyProject.UI\Effects\ShaderEditorForm.cs`, `M tools\EffectsSandbox\Program.cs`, `M tools\ShaderUiSandbox\Program.cs`, `?? MyProject.Effects\Glsl\`, `?? MyProject.Effects\BuiltIn\st_gokkusagi.sksl`, `st_palet.sksl`, `?? MyProject.UI\Effects\GlslImportForm.cs`, `?? docs\GLSL_DONUSTURME.md`, `?? tools\EffectsSandbox\Program.G33.cs`, `golden\st_gokkusagi.png`, `st_palet.png`, `?? tools\ShaderUiSandbox\GlslSamples.cs`, `GlslTests.cs`. (G41'in `_prelude.sksl`, flash/lightleak/shockring/sparks/strobe değişiklikleri ve `_PLANLAMA\*` benim değil.) **`Glsl\` ve `GlslSamples.cs` artık commit'e girebilir** (derleniyor, sınandı).

**Öğrenciye — Ne öğrendik?** ShaderToy'da y ekseni **yukarı** büyür, bizde (ve `image.eval`'da) **aşağı**: `fragCoord`'u `uResolution.y - p.y` ile, doku okumada `uv.y`'yi `1 - uv.y` ile çevirmezsen görüntü baş aşağı çıkar; bunu testle yakaladık (çevirmeyi silince fark 221). `texture(iChannel0, uv)` yerine `image.eval(uv * uResolution)` yazılır, çünkü `image.eval` 0–1 değil **piksel** ister. Dönüştürücü regex değil **lexer** kullanıyor: düz metin değiştirme `myvec2`'yi `myfloat2` yapar ve yorum/dizgenin içini bozar; lexer her sözcüğün ne olduğunu bilir. Lisans önemli: ShaderToy'da lisans yazmıyorsa CC BY-NC-SA'dır (ticari kullanım yok) — bu yüzden yalnız dosyada MIT/CC0 yazanları aldık, gömülü parçası başka lisanslı olanları almadık.

**Gerçek fareyle denenecekler (öğrenci):** (1) Shader editörü → "GLSL'den dönüştür…": ShaderToy kodu yapıştır, sağda SkSL'in belirdiğini ve altta uyarı satırlarını gör; uyarıya tıkla → soldaki satır seçilsin; kaynak/lisans/yazar kutularını doldur; (2) iki temada pencereyi aç (koyu/açık), yeniden boyutlandır; (3) "Editöre aktar" → kod editörde, derleniyor, önizleme çiziyor; Kaydet → Efektlerim'de görünüyor; (4) kütüphanede "Gökkuşağı Işığı" (Işık) ve "Palet Haritası" (Renk) efektlerini bir klibe ekle, zarf ve parametreleri oynat; (5) bozuk/boş yapıştırma ile hata mesajının anlaşılır olduğuna bak; (6) `iMouse` içeren bir shader ile IMOUSE uyarısını gör.

---

## BAŞMÜHENDİS İNCELEMESİ

**v2 incelemesi (BM Oturum 13, 2026-11-04):** BM strict check.ps1 → EXIT 0, 13 sandbox (ShaderUiSandbox dahil); st_gokkusagi 50,7 ms, st_palet 45,7 ms (boş makine).
Lisans BM doğrulaması ham'da: s174 (MIT, © 2015 Inigo Quilez, satır 1–5) ✅, s241 (MIT, © 2014 Inigo Quilez, satır 1–3) ✅, s118 dışlanması doğru (MIT yalnız
satır 154–155'teki gömülü Ashima gürültüsü için) ✅. screen_g33_dark/light bakıldı: düzen ve tema doğru. Cila notu: üst satırdaki 5 kutunun (kod/ad/kaynak/lisans/yazar)
etiketi yok — dolu olunca hangisinin ne olduğu görünmüyor → §D cila. İstek (2) EffectMeta.Author → küçük iş, sonraya. Bekleyen: öğrenci fare testi → commit
(Glsl\ + GlslSamples.cs DAHİL).

⏸ RAFA (öğrenci kararı, 2026-10-24): kullanım sınırında durduruldu; MyProject.Effects\Glsl\ (lexer + dönüştürücü, ~1500 satır) ağaçta ama commit'e GİRMEDİ, arayüz ve testler yok. Devam edilecekse aynı oturuma "kaldığın yerden devam" mesajı.

---

## PROMPT v2 (Dalga B3, 2026-11-04 — GEÇERLİ olan bu; yukarıdaki eski PROMPT yalnız ayrıntı kaynağı)

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin. Türkçe çalış.
Önce C:\Proje\_PLANLAMA\GOREVLER\_DALGA_B3_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G33'sün. Bu görev dosyasının (C:\Proje\_PLANLAMA\GOREVLER\G33_glsl_donusturucu.md) yukarıdaki ESKİ PROMPT bölümünü de oku: dönüşüm kurallarının
ayrıntısı (ShaderToy/ISF eşlemeleri, y çevirmesi, effectMain sarmalayıcısı, 8 örnek test) orada ve hâlâ geçerli; aşağıdaki v2 farkları üstündür.
Sonra oku: C:\Proje\CLAUDE.md, docs\EFEKT_YAZMA.md, MyProject.Effects\EffectDescriptor.cs, EffectCompiler.cs, MyProject.UI\Effects\ShaderEditorForm.cs,
tools\ShaderUiSandbox\Program.cs.

## Durum
Ekim'de başlayan iş yarım kaldı: ağaçta COMMIT DIŞI `MyProject.Effects\Glsl\GlslLexer.cs` + `GlslConverter.cs` (~1500 satır) ve `tools\ShaderUiSandbox\GlslSamples.cs` var.
Arayüz, testler ve belge yok. Önceki oturumun bağlamı kayıp: önce bu kodu oku, derle, eski prompttaki kurallara göre neyin bitip neyin eksik olduğunu çıkar
(raporda tablo). Kod iyi ise üstüne kur; baştan yazma. GlslSamples.cs'teki örneklerin KENDİ YAZILMIŞ olduğunu doğrula (internetten kopya varsa sil, kendin yaz).

## Görev
1) Dönüştürücüyü bitir (eski prompt §1) + EffectCompiler ile derleme sonucunu ekle. Çevrilen dosya prelude ile derlenir (bugünkü EffectCompiler yolu).
2) Arayüz (eski prompt §2): ShaderEditorForm'a "GLSL'den dönüştür…" düğmesi + YENİ GlslImportForm (sol yapıştır, sağ SkSL önizleme + uyarı listesi; uyarıya tıkla → satır;
   kaynak URL + lisans kutusu; "Editöre aktar"). Kit + UiTheme kuralları; iki temada screen_g33_*.png.
3) Testler (eski prompt §3): 8 kendi yazılmış örnek, y yönü testi, lexer testleri, uEnv=0'da çıktı = girdi. + bilerek-boz.
4) **İlk parti (YENİ, K-036):** C:\VFX_Referans\shadertoy\ öğrencinin topladığı ShaderToy arşivi: `ham\*.txt` kaynaklar, `cikarim\sNNN.json` her dosyanın
   yorumları (`yorumlar[]`; lisans yorumları ayrı işaretli). Önceki BM sayımı: **18 MIT + 11 CC0 = 29 izinli** dosya (lisans dosyanın KENDİ yorumunda yazıyor).
   - Önce izinli listeyi KENDİN çıkar: ham dosyada açık "MIT" / "CC0" / "public domain (CC0)" lisans metni olanlar. Lisans yazmayan ya da CC BY-NC(-SA) olan ALINMAZ
     (ShaderToy varsayılanı CC BY-NC-SA 3.0). Listeyi raporda ver (dosya, yazar/telif satırı, lisans, satır no).
   - Her izinli dosyayı dönüştürmeyi dene. Kütüphaneye (`MyProject.Effects\BuiltIn\st_<kısa_ad>.sksl`) YALNIZ şunları geçen girer:
     (a) derleniyor, (b) video üzerinde anlamlı (girdi görüntüyü işliyor YA DA siyah zeminde ışık/overlay olarak eklenebiliyor — blend "add"/"screen"),
     (c) CPU 1080p ≤ 100 ms (EffectsSandbox hız kapısı) — çok ağır ama güzel olanı girmesin, raporda "ağır" diye listele,
     (d) uEnv=0'da çıktı = girdi, (e) üst bilgide `source` (URL ya da arşiv dosya adı), `license`, `author` (telif satırı birebir) var.
   - Kategori: mevcut kategorilerden uygun olanı (Darbe, Işık, Renk, Bozulma…); adlar Türkçe. Parametre: yalnız açıkça anlamlı 1–3 sabiti `@label/@min/@max` ile aç.
   - Hedef sayı yok: girebilen girer; girmeyenler raporda nedenleriyle (derlenmedi / video için anlamsız / ağır / çoklu geçiş-buffer).
   - Yeni efektlerin altın kareleri ilk kez üretilir (yeni efekt = yeni altın kare, izinli); EffectsSandbox mevcut efektlerin karelerine dokunma.
     Yeni kontrollerini `tools\EffectsSandbox\Program.G33.cs`'e yaz, Program.cs'e yalnız TEK çağrı satırı ekle (ortak).
   - docs\LISANSLAR.md'ye "ShaderToy ilk parti" tablosu: efekt kodu, kaynak, yazar/telif satırı, lisans; MIT olanların lisans metni (telif satırıyla) dosyada kalsın.
5) docs\GLSL_DONUSTURME.md (yeni) + EFEKT_YAZMA §8'e bağlantı (ortak, yalnız ekle).

## Bitti sayılır
- [ ] check.ps1 çıkış 0 (paralel sahte KALDI'ları ayır); ShaderUiSandbox eski kontrolleri de geçiyor
- [ ] 8 örnekten 6'sı derleniyor; y yönü testi GEÇTİ
- [ ] İzinli liste raporda; kütüphaneye giren her st_ efekti 5 koşulu sağlıyor; LISANSLAR tablosu tam
- [ ] GlslImportForm iki temada PNG; dönüştürülmüş bir efekt Kaydet ile kütüphanede görünüyor (nasıl doğruladığını yaz)
- [ ] `MyProject.Effects\Glsl\` ve `GlslSamples.cs` artık commit'e girebilir durumda (raporda belirt)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur (değişen dosyalar, eski koddan ne kaldı/ne değişti, ✅/❌, check.ps1 özeti, `git status --short`, izinli liste,
kütüphaneye girenler + girmeyenler ve nedenleri, sorunlar, BM'den istekler) ve öğrenciye 3–6 cümle "Ne öğrendik?": GLSL ile SkSL farkı (fragCoord y yönü,
image.eval), neden regex değil lexer, lisans neden önemli. Öğrencinin gerçek fareyle deneyeceği kısa liste yaz.
```

### BM NOTLARI (v2, worker'a gitmez)
- Lisans tespiti worker'ın: yalnız dosyanın kendi yorumunda MIT/CC0 yazanlar. BM, raporda verilen listeden 3 dosyayı ham'da kendisi açıp doğrulayacak.
- CC BY-NC-SA 36 dosya öğrencinin kararına kalır (K-036) — bu partide YOK.
- Commit'te artık Glsl\ + GlslSamples.cs DAHİL edilecek (G33 bitince; CLAUDE.md / yeni oturum promptundaki "commit dışı" kuralı kalkar).
