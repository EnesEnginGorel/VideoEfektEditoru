# G78 · GLSL çevirici v2: önişlemci, while, dış döngü değişkeni, doku yerine gürültü, anlaşılır "program çok büyük"

| Alan | Değer |
|---|---|
| Faz / Gün | 2026-12-09, öğrenci isteği ("çeviride düzeltilebilecek yerleri otomatik yap") |
| Bağımlılık | 939f651 |
| Tahmini boyut | orta |
| Durum | ✅ onaylandı (2026-12-16) · G78-b açık |

> BM ön çalışması (scratchpad, elle çeviri): öğrencinin denediği iki ShaderToy shader'ı.
> (1) Küp ızgara: `#ifdef GL_ES`, makro fonksiyonu `NOISESTEP` (çok satırlı, deyim makrosu), `uint` Murmur3 hash, `int n; for (n = 0; …)`
>     → elle çevrildi, DERLENDİ, doğru göründü (1080p CPU 443 ms).
> (2) Kara delik: `#define` sabitler, iki `while`, `texture(iChannel0..3)` (biri vec3 koordinatlı = 3B doku), `iMouse`, değiştirilen global, struct.
>     → elle çevrildi ama Skia "program is too large" (döngü açılımı: 200 adım × iç içe gürültü); 32 adımda derlendi ama görüntü yanlış, 1080p 16,6 sn/kare.
>     Sonuç: bu tür 3B sahneler efekt olamaz; çevirici bunu anlaşılır söylemeli.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Önce oku
1. C:\Proje\CLAUDE.md (kurallar + tuzaklar: SkSL yerleşik adları, uniform kuralları, belirlenimlilik).
2. C:\Proje\docs\GLSL_DONUSTURME.md (çeviricinin bugünkü kuralları ve uyarı kodları) ve docs\EFEKT_YAZMA.md §9 (derleme hataları).
3. MyProject.Effects\Glsl\GlslConverter.cs (≈ 1370 satır: Grep -n ile bölüm bölüm; uyarılar ~545, ~893, ~917, ~945), aynı klasördeki öteki dosyalar.
4. tools\ShaderUiSandbox\GlslTests.cs (bugünkü testler; kalıbı izle).
5. MyProject.Effects\BuiltIn\_prelude.sksl (hazır yardımcılar: hash12, noise2 …).
Bağlam kuralı: büyük dosyayı baştan sona okuma (Grep + offset/limit ± 40 satır); sandbox çıktısını süz. WORKER RAPORU taslağını iş ilerledikçe güncelle.
Bu dalgada başka worker yok; ama ekran kilitli olabilir: EditorUiSandbox KOŞMA (ShaderUiSandbox'ın gerçek fare kontrolleri kilitliyse BİLGİ/KALDI verebilir, raporda ayır).

## Görev — neden
Öğrenci ShaderToy'dan shader çevirmeyi deniyor; çevirici bugün birçok şeyi yalnız UYARIYLA bırakıyor, sonra Skia derleyemiyor.
Otomatik düzeltilebilenleri otomatik yapacağız; düzeltilemeyenleri (uint/bit hash, çok büyük program) anlaşılır Türkçe açıklayacağız.

## A. Gerçek bir mini önişlemci (çevirinin İLK adımı)
- `#define AD değer` (nesne), `#define AD(a,b) gövde` (fonksiyon benzeri; ÇOK SATIRLI `\` devamlı ve DEYİM makroları dahil: ör. `h ^= f(x); h = …;`),
  `#undef`, `#if / #ifdef / #ifndef / #elif / #else / #endif` (defined(...), sayı karşılaştırmaları, && || !). `GL_ES` tanımlı sayılır (ShaderToy WebGL'de öyle).
- Makrolar kullanıldığı yerde açılır (fonksiyon benzerinde argüman yerine koyma, iç içe makrolar; özyineleme koruması). Basit sayı sabiti makroları bugünkü gibi `const` olabilir.
- `precision highp float;` gibi satırlar silinir. `#version`, `#extension` sessizce düşer (uyarı BİLGİ).
- Bugünkü PREPROCESSOR / MACRO_FUNCTION / MACRO_EXPANDED uyarıları yalnız GERÇEKTEN çevrilemeyen durumda (ör. ## birleştirme, #include) kalır.

## B. Döngüler
- `while (koşul) gövde` → `for (int _wN = 0; _wN < SINIR; _wN++) { if (!(koşul)) break; gövde }`. SINIR: koşulda `x < SABİT` (ya da `SABİT > x`) varsa o sabit, yoksa 256 + uyarı (WHILE_BOUNDED: "en çok 256 adıma sınırlandı").
  `do { } while (koşul);` → `for (…) { gövde; if (!(koşul)) break; }`.
- Döngü değişkeni for'un dışında tanımlıysa (`int n; for (n = 0; n < 40; ++n) {…}`): `for (int _nI = 0; _nI < 40; _nI++) { n = _nI; gövde; n = _nI + 1; }`
  (break'te n = o anki indeks, normal bitişte n = 40 — orijinalle aynı). Gövdede `continue` varsa uyarı.

## C. Girdiler
- `texture(iChannelN, vec2)` — N = 0 bugünkü gibi giriş görüntüsü. N ≥ 1 (ve iChannel0'ın vec3 koordinatla okunması) → kodla gürültü:
  2B: `noiseTex2(uv)` (256×256'lık kafeste texel başına hash, ikili doğrusal karıştırma, float4 RGBA, tekrarlı) ; 3B: `noiseTex3(p)` (3B değer gürültüsü, 32'lik tekrarlı).
  Uyarı TEXTURE_SUBSTITUTE: "iChannelN dokusu kodla gürültüyle değiştirildi; görüntü orijinalden farklı olabilir (ShaderToy'un gürültü dokuları gibi davranır)."
  `textureLod`, `texelFetch` aynı kurala. Küp doku (samplerCube) → çevrilemez, CUBEMAP hatası.
- `iMouse` → `float4(0.0)` + uyarı (MOUSE). `iFrame`, `iTime`, `iResolution` bugünkü eşlemeleri kontrol et; `iDate`, `iChannelResolution`, `iSampleRate` için mantıklı sabit + uyarı.
- Bu yardımcılar (hash31, noise3, noiseTex2, noiseTex3) _prelude.sksl'e EKLENİR (yorumda "ne yapar, gözle nasıl görünür"); mevcut yardımcılar ve altın kareler DEĞİŞMEZ.

## D. Değiştirilen global değişken
- Fonksiyon içinde atanan const olmayan global (ör. `vec3 camPosition = …;` sonra `camPosition = …`): Skia bunu derliyor mu ÖLÇ (küçük örnekle). Derliyorsa dokunma.
  Derlemiyorsa: uyarı (GLOBAL_WRITE) + ipucu "yerel değişkene çevirip parametreyle geçirin" (otomatik çeviri gerekmez).

## E. Anlaşılır hatalar
- Skia'nın "program is too large" hatası → Türkçe: "Shader çok büyük: Skia döngüleri açıyor (adım sayısı × iç fonksiyonlar). Döngü sınırını (ör. MAX_ITER) düşürün, iç döngüleri ve gürültü katmanlarını azaltın;
  3B ışın yürüyüşü (raymarching) sahneleri genelde efekt olarak çalışmaz — ayrı render edip video olarak ekleyin." (EffectCompiler'daki hata eşlemesi; satır 0 yerine en büyük döngünün satırı biliniyorsa onu göster.)
- `uint` / bit işleçleri: çevrilemez (UINT/INT_OP kalır) ama ipucu güçlenir: "rastgele sayı (hash) için kullanılıyorsa hash12(p) / hash31(p) ile değiştirin; sayılar aynı olmaz, rastgelelik aynı kalır." Murmur/PCG gibi tanınan hash
  fonksiyonu adı (scramble, murmur, pcg, hash…) uint döndürüyorsa uyarıda "bu bir hash fonksiyonu gibi görünüyor" de.

## F. Testler — tools\ShaderUiSandbox\GlslTests.cs'e EKLE (GEÇTİ/KALDI)
**ÖNEMLİ: ShaderToy'daki başkalarının kodunu depoya KOYMA (lisans: varsayılan CC BY-NC-SA).** Testler için her kalıbı gösteren KENDİ küçük GLSL örneklerini yaz.
1. Önişlemci: nesne/fonksiyon/çok satırlı deyim makrosu, iç içe makro, #ifdef GL_ES iki kolu, #if sayı, #undef → çeviri derleniyor ve beklenen kolu içeriyor.
2. while (sabit sınırlı ve sınırsız) + do-while → derleniyor; sabit sınırlı örnekte sonuç bir referans hesapla aynı (küçük bir sayı dizisi döngüsü, tek piksel değeri).
3. Dış döngü değişkeni: break'li ve break'siz örnekte döngü sonrası n'nin değeri orijinal anlamla aynı (renk değerinden okunur).
4. iChannel1 2B ve iChannel0 vec3 → derleniyor, TEXTURE_SUBSTITUTE uyarısı var; noiseTex2/noiseTex3 belirlenimli (iki kez aynı) ve [0,1] aralığında.
5. iMouse → uyarı + derleniyor. samplerCube → CUBEMAP hatası, çeviri durur (yarım çıktı yok).
6. "program is too large" → Türkçe mesaj ve ipucu (büyük açılımlı örnekle üret).
7. uint hash örneği → UINT + "hash fonksiyonu gibi görünüyor" ipucu.
8. Var olan GlslTests ve ShaderUiSandbox kontrolleri aynen GEÇTİ; EffectsSandbox (altın kareler, prelude eklemesi sonrası) aynen GEÇTİ.

## G. Belge
docs\GLSL_DONUSTURME.md: yeni otomatik kurallar tablosu, yeni uyarı kodları, "çevrilemeyenler" listesi (Buffer A/B, küp doku, ses/klavye girdisi, uint hash birebir, çok büyük 3B sahneler) ve
**lisans notu:** "ShaderToy shader'larının varsayılan lisansı CC BY-NC-SA 3.0'dır: yazar başka lisans vermediyse ticari kullanılamaz."

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata, yeni uyarı yok
- [ ] F 1–8 GEÇTİ
- [ ] GLSL_DONUSTURME.md güncellendi

## DOKUNMA
- Yalnız: MyProject.Effects\Glsl\ (hepsi), MyProject.Effects\EffectCompiler.cs (yalnız hata eşlemesi), MyProject.Effects\BuiltIn\_prelude.sksl (yalnız EKLE), docs\GLSL_DONUSTURME.md, tools\ShaderUiSandbox\GlslTests.cs (+ gerekirse Program.cs'te tek çağrı satırı).
- Arayüz (ShaderEditorForm, dönüştürme penceresi) DEĞİŞMEZ: yeni uyarılar mevcut listeye düşer.
- `git commit` ATMA; check.ps1 KOŞMA (BM koşar).

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, maddeler ✅/❌, sandbox özetleri, D maddesinin ölçüm sonucu, `git status --short`,
sorunlar/tahminler, öğrenciye 3–6 cümlelik "Ne öğrendik?" (neden Skia while'a ve uint'e izin vermiyor; önişlemci nedir).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İnceleme: öğrencinin iki shader'ını (scratchpad'deki kaynak: sohbet) çevirici v2'ye BM kendisi verir: (1) hiç elle düzeltme olmadan derlenmeli, (2) anlaşılır "çok büyük" + doku uyarılarıyla durmalı.
- Prelude eklemesi altın kareleri bozmamalı (kullanılmayan fonksiyon derlemede atılır).

---

## WORKER RAPORU

**Durum: bitti (commit atılmadı, check.ps1 / EditorUiSandbox koşulmadı).**

**Değişen dosyalar**
- YENİ `MyProject.Effects\Glsl\GlslPreprocessor.cs` — jeton tabanlı önişlemci (#define nesne/fonksiyon/çok satırlı/deyim makrosu, #undef, #if/#ifdef/#ifndef/#elif/#else/#endif, defined(), sayı ifadeleri, GL_ES tanımlı). **Satır sayısını korur** (silinen satır boş kalır, çok satırlı çağrı ilk satıra sığar) → uyarı satırları bozulmaz.
- YENİ `MyProject.Effects\Glsl\GlslLoopRewriter.cs` — while / do-while → sabit sınırlı `for`+`break`; dış sayaçlı `for (n = 0; n < N; ++n)` → `{ n = 0; for (int _nI …) { n = _nI; … n = _nI + 1; } }`. Satır sayısını korur.
- `MyProject.Effects\Glsl\GlslConverter.cs` — ctor'da önişlemci + döngü geçişi; iChannel1..3 ve vec3 okunan iChannel0 → `noiseTex2/3` (+ textureLod/texelFetch) + `TEXTURE_SUBSTITUTE`; `iChannelResolution[i]` → `iChannelResolution_sk(i)`; `iSampleRate`, `iChannelTime`; `samplerCube` → `CUBEMAP` (Sksl boş, hata); UINT/INT_OP ipucu güçlendi ("hash fonksiyonu gibi görünüyor"); `GLOBAL_ASSIGN` → `GLOBAL_WRITE` (yalnız derleme başarısızsa kalır).
- `MyProject.Effects\EffectCompiler.cs` — yalnız hata eşlemesi: "program is too large" → Türkçe mesaj; satır = en çok adımlı sabit `for`.
- `MyProject.Effects\BuiltIn\_prelude.sksl` — yalnız SONA ekleme: `hash31`, `noise3`, `texelHash2/3`, `noiseTex2`, `noiseTex3` (yorumlu).
- `docs\GLSL_DONUSTURME.md` — G78 bölümü (otomatik kurallar, yeni kodlar, çevrilemeyenler, lisans notu), tablo satırları.
- `tools\ShaderUiSandbox\GlslTests.cs` — `RunG78` (RunConverter sonundan çağrılır; Program.cs'e dokunulmadı). Örneklerin hepsi bana ait (üçüncü taraf kod yok).

**Maddeler:** A ✅ B ✅ C ✅ D ✅ (ölçüldü) E ✅ F1–F8 ✅ G ✅

**D ölçümü:** Skia fonksiyon içinde değiştirilen global değişkeni (`vec3 cam = vec3(0.0); void setup() { cam = …; cam.x *= 0.5; }`) **derliyor ve doğru çalıştırıyor** (render: rgb 128,128,64 beklenenle aynı). Bu yüzden çeviriye dokunulmadı; eskiden her durumda verilen `GLOBAL_ASSIGN` uyarısı yanıltıcıydı → `GLOBAL_WRITE` adıyla yalnız DERLEME BAŞARISIZSA kalıyor (ipucu: "yerel değişkene çevirip parametreyle geçirin").

**Sandbox özeti**
- ShaderUiSandbox: `TÜM KONTROLLER GEÇTİ (113)`, çıkış 0 (eski kontroller + 17 yeni G78 kontrolü; gerçek fare kontrolleri de geçti, ekran kilitli değildi).
- EffectsSandbox (altın kareler, prelude eklemesi sonrası): `TÜM KONTROLLER GEÇTİ` (1432 kontrol), çıkış 0 (çıktıda 15 satır "KALDI" sözcüğü geçiyor: bunlar "bilerek-boz" kontrol adlarındaki metin, başarısız kontrol yok).
- `dotnet build MyProject.sln`: 0 hata, Effects/Glsl/test projelerinde yeni uyarı yok (var olan CS0618/CS0649 uyarıları eskiden de vardı).

**Sapmalar / tahminler**
- Görev metni `iMouse` için "MOUSE" kodu dedi; mevcut testler (G33) `IMOUSE` bekliyor → kod `IMOUSE` olarak KALDI.
- Fonksiyon makrosu ve nesne makroları artık C gibi **parantezsiz metin** olarak açılır (eski nesne makrosu parantez sarıyordu); gerçek önişlemci anlamı bu.
- `while` sınırı yalnız **tamsayı** sabitten alınır (`i < 40`, `N > i`); `x > 0.1` gibi float karşılaştırmada 256 + `WHILE_BOUNDED` (float sayaç adım sayısı bilinemez).
- Bilinen sınır: dış-sayaç kalıbı yalnız `n = SABİT; n < SABİT|<=; n++ / ++n / n += 1` biçimini çevirir; ötesi `LOOP_OUTER_VAR` uyarısı. `noiseTex2/3` ShaderToy'un gerçek gürültü dokularıyla aynı DEĞİL (benzer istatistik).
- BM'nin elle çevirdiği iki gerçek ShaderToy shader'ı bu worker'a verilmedi, denenmedi (lisans); BM kendi incelemesinde deneyecek.

**git status --short**
```
 M MyProject.Effects/BuiltIn/_prelude.sksl
 M MyProject.Effects/EffectCompiler.cs
 M MyProject.Effects/Glsl/GlslConverter.cs
 M docs/GLSL_DONUSTURME.md
 M tools/ShaderUiSandbox/GlslTests.cs
?? MyProject.Effects/Glsl/GlslLoopRewriter.cs
?? MyProject.Effects/Glsl/GlslPreprocessor.cs
(+ başkasının dokunduğu: _PLANLAMA/YOL_HARITASI.md, G78 görev dosyası, HOCA_ANLATIM_REHBERI.pdf)
```

**Öğrenciye: Ne öğrendik?**
Önişlemci, derleyici kodu görmeden önce metni kopyala-yapıştır gibi değiştiren ön adımdır: `#define KARE(x) ((x)*(x))` hesap yapmaz, yalnız metni yerine koyar; `#ifdef` ise koda hangi kolun gireceğini seçer. SkSL'de önişlemci olmadığı için çevirici bunu kendisi yapar. Skia `while`'a izin vermez çünkü döngüleri **açar** (unroll): kaç adım döneceğini derleme anında bilmek ister; biz de döngüyü sabit sınırlı `for` yapıp koşulu içeride `break` ile deneriz. `uint` ve bit işleçleri (`<< ^ &`) ise farklı ekran kartlarında aynı sonucu garanti edemediği için SkSL'de yoktur; rastgele sayı için float'la çalışan `hash12/hash31` kullanılır (sayılar aynı olmaz, rastgelelik aynı kalır). ShaderToy'un gürültü dokusunu da kodla ürettiğimiz gürültüyle değiştirdik: görüntü benzer ama birebir aynı değil.

---

## BAŞMÜHENDİS İNCELEMESİ
_(2026-12-16, BM)_ — Sonuç: ✅ onay + G78-b (gerçek dünya bulguları)
- Diff okundu: önişlemci + döngü yeniden yazıcı satır sayısını koruyor; prelude eklemeleri yalnız sona (altın kareler değişmez, EffectsSandbox GEÇTİ);
  "too large" → Türkçe mesaj + en büyük döngünün satırı; CUBEMAP yarım çıktı üretmiyor; GLOBAL_ASSIGN → GLOBAL_WRITE ölçümle gerekçeli. Derleme 0 hata.
- Öğrencinin iki ShaderToy kaynağı bu oturumda yoktu (scratchpad'de yalnız BM'nin elle SkSL'leri kalmış) → yerine **gokayfem/glsl-studies (MIT)** ile gerçek deneme:
  6 VFX + 4 showcase, **0/10 derlendi**. G78'in kapsamı dışında kalan, ama gerçek dünyada sık görülen nedenler → **G78-b**:
  1. **`uniform vec2 uResolution; uniform float uTime; out vec4 fragColor;` lehçesi** (WebGL2 "standalone"): çevirici bu adları motorun adlarıyla çakışan
     bilinmeyen uniform sayıp `uResolution_glsl = float2(0.0)` yapıyor → "division by zero". En ucuz ve en etkili düzeltme: bu adları motorun uniform'larına bağla
     (`gl_FragCoord` zaten çevriliyor). 6 VFX'in hepsi buna takıldı.
  2. `uint` / PCG hash (showcase'lerin hepsi ortak kitaplığı gömüyor): uyarı + ipucu doğru, ama otomatik çeviri yok → hash fonksiyonu tanınınca gövdesini
     float hash'e (hash12/hash31, boyuta göre) **otomatik değiştir** (sayılar değişir, rastgelelik kalır; TEXTURE_SUBSTITUTE gibi uyarıyla).
  3. Tamsayı `%` → `int(mod(float(a), float(b)))` otomatik (uyarı zaten bunu öneriyor).
  4. `dFdx/dFdy/fwidth`: çoğunlukla kenar yumuşatma için → `fwidth(x)` yerine sabit `1.0 / uResolution.y` ölçekli yaklaşık polyfill + uyarı.
  5. `inverse`/`transpose`, dizi kurucusu `vec2[](…)`: 2×2/3×3 polyfill; dizi kurucusu açıkça hata kalabilir.
  6. Derlenen sahneler (oni bıçak: 92 adım × gürültü; nova "too large") CPU'da ağır olacak → üretici + GPU yolu; ms ölçümü G78-b raporunda.
- Strict: `%TEMP%\bm_check_strict_g78.txt` (sonuç SESSION_LOG'da).
