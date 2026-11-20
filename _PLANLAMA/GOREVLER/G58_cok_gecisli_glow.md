# G58 · Çok geçişli efekt (`@pass`) + glow / bloom, ışık huzmesi, kaliteli bulanıklık

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D1 (G65 ‖ G58) |
| Bağımlılık | G41 ışık efektleri v2 ✅, G54 GPU çizim ✅, G57-A efekt biçimi v3 ✅ |
| Tahmini boyut | büyük |
| Durum | 📝 prompt hazır → başlatıldı |
| Kaynak | MIMARI_ONERI_v2 §9.3-A, K-042 (Aralık'a G58), EKSIKLER C30/C45-4/C65 (bloom/glow en çok aranan eksik) |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D1_ORTAK.txt dosyasını oku (ortak kurallar + dosya sahipliği; _PLANLAMA'da okuyabileceğin TEK başka dosya o ve bu görev dosyası).
Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev
Bugün her efekt TEK geçiş: tek bir SkSL `main`, karenin her pikseli için bir kez çalışır. Glow/bloom gibi efektler bunu aşamaz: geniş, yumuşak bir parıltı için
yüzlerce komşu piksel okumak gerekir (CPU'da her `image.eval` ≈ 15 ms/1080p → imkânsız). Çözüm (MIMARI §9.3-A): **çok geçişli efekt**.
Efekt birkaç küçük shader'dan oluşur; ara sonuçlar KÜÇÜK dokulara (1/2, 1/4, 1/8 çözünürlük) çizilir; küçük dokuda bulanıklık çok ucuzdur; son geçiş tam çözünürlükte birleştirir.
Efekt yine TEK .sksl dosyasıdır (K-019, docs\EFEKT_YAZMA.md).

### 1. Biçim: `// @pass` bölümleri (tasarım BM'nin; ayrıntıyı sen tamamla, EFEKT_YAZMA.md'ye §14 olarak yaz)
```
/*{ "schemaVersion":1, "code":"glow", ..., "blend":"normal" }*/
// @pass bright scale=0.5
uniform shader image;           // her geçişte: efektin GİRDİ karesi (tam çözünürlük)
uniform float threshold;        // @label "Eşik" @min 0 @max 1 @default 0.7 @desc "..."
half4 main(float2 p) { ... }    // parlak kısmı ayır

// @pass blurH scale=0.25 in=bright
uniform shader bright;          // önceki geçişin çıktısı, ADIYLA
...
// @pass blurV scale=0.25 in=blurH
...
// @pass final in=blurV            (scale verilmezse 1 = tam çözünürlük; SON bölüm efektin çıktısıdır)
uniform shader image;
uniform shader blurV;
...
```
Kurallar:
- `// @pass` satırı yoksa dosya eskisi gibi tek geçiştir (BÜTÜN mevcut 47 efekt DEĞİŞMEDEN derlenir, altın kareler bayt bayt aynı).
- Her bölüm ayrı derlenir; `_prelude.sksl` her bölümün başına eklenir; hata satır numarası DOSYANIN satırına eşlenir (bugünkü satır düzeltmesi gibi) ve hata hangi geçişte olduğunu söyler.
- `scale` ∈ {1, 0.5, 0.25, 0.125}; ara doku boyutu = ceil(W·scale) × ceil(H·scale). `in=` virgülle en çok 3 ad (yalnız ÖNCEKİ geçişler); `image` her geçişte kullanılabilir.
  Bir geçiş, adını `uniform shader <ad>;` ile okur. Bildirilmemiş ad, ileri başvuru, döngü, yinelenen ad, 8'den fazla geçiş → anlaşılır hata (+ geçerli adlar, "bunu mu demek istediniz").
- Koordinat: her geçişin `main(p)`'si KENDİ çıktı dokusunun pikselindedir. Küçük dokuyu okurken koordinat ölçeği motorun işi olmalı (child shader'a yerel matris ya da
  `uResolution` her geçişe kendi boyutu + yeni standart uniform `uPassScale`); efekt yazarı tek bir kural öğrensin: "bir dokuyu okurken `p`'yi o dokunun boyutuna çevir" GİBİ
  karmaşa olmasın. Önerim: motor her `uniform shader X`'i, çağıran geçişin piksel uzayında örneklenecek şekilde ölçek matrisiyle bağlasın (yani yazar hep kendi `p`'siyle okur) — seçimini belgeye yaz.
  Küçük doku büyütülürken doğrusal süzme (bilinear) kullanılsın.
- Kullanıcı parametreleri (`// @label …`) hangi bölümde yazılırsa yazılsın TEK listede toplanır; aynı ad iki bölümde farklı tanımlanırsa hata. Her geçişe yalnız kendi bildirdiği uniform'lar atanır
  (CLAUDE.md tuzağı: bildirilmemiş uniform hata verir). Standart uniform'lar (uEnv, uIntensity, uScale, uSeed …) her geçişte kullanılabilir; `uScale` küçük geçişte de 1080p→çıktı oranıdır, piksel uzunlukları geçişin ölçeğiyle ayrıca çarpılır (belgede örnekle anlat).
- Zarf/Mix/blend: yalnız SON geçişin çıktısı efektin çıktısıdır; Mix, blend, lineer ışık karışımı (EffectChain.ApplyOne'daki bugünkü kod) son geçişe bugünkü gibi uygulanır.
  Efekt etkisizken (uEnv = 0 ya da Mix = 0) motor ara geçişleri hiç çalıştırmasın (hız).
- Ara dokular efekt örneği başına bir kez ayrılır ve yeniden kullanılır (CLAUDE.md kare tamponu kuralı; boyut değişince yeniden). CPU'da CPU, GPU'da GPU (RenderTarget.CreateSibling). GPU yolu G54'teki prob mantığıyla
  korunur (shader GPU'da derlenmezse GpuException → CPU'ya düşme). SKRuntimeShaderBuilder tuzağı (CLAUDE.md): geçiş başına tek builder, ömür boyu.
- Uygulama yerleri: EffectCompiler/CompiledEffect (çok bölümlü derleme; public API korunur — tek geçişli efektte bugünkü nesne, çok geçişlide yeni bir iç yapı), EffectDescriptor/EffectMeta (geçiş listesi),
  EffectChain.ApplyOne (geçişleri sırayla çalıştır), EffectTrial (vfxcli check-effect ve uygulamadaki Shader editörü çok geçişli efekti denesin + ağırlık ölçsün), EffectCache/EffectInstanceFactory gerekiyorsa.

### 2. Üç yeni yerleşik efekt (MyProject.Effects\BuiltIn\, kategori "Işık" / "Bozulma"; G57-A biçimi: styles + @dice + @group advanced)
a) **glow** "Parıltı (Bloom)": eşik + yumuşak diz (knee) ile parlak kısmı ayır (1/2) → 1/4 ve 1/8'de ayrılabilir Gauss bulanıklığı (yatay + dikey; 1/8 katman daha geniş hale verir) → son geçişte
   iki genişliği topla, renk tonu ile çarp, kareye LİNEER ışıkta ekle + yumuşak tavan `c/(1+k·c)` (G41 ile aynı fikir; `_prelude` yardımcılarını kullan).
   Parametreler: threshold (0–1, 0.7), knee (0–0.5, 0.1), radius (`@unit px`, 4–120, 32), intensity (0–3, 1.0), tint `@color` (#FFFFFF), wide (0–1, 0.5: geniş halenin payı).
   Stiller (3–5): "Yumuşak rüya", "Neon", "Güneşli", "Sinematik ince". Zarf varsayılanı: sürekli efekt gibi (attack 0, uzun hold — mevcut vignette/colorgrade'in zarfına bak, aynısını kullan).
b) **lightrays** "Işık huzmesi" (god rays): parlak kısmı 1/2'de ayır → 1/4'te merkezden ışınsal bulanıklık (merkez = `handles` ile ekranda sürüklenen nokta, G57-A §13.4), örnek sayısı sabit ≤ 24 → son geçişte add.
   Parametreler: centerX/centerY (0–1), length (0–1), threshold, intensity, tint.
c) **gaussblur** "Bulanıklık (kaliteli)": 1/2 ya da 1/4'te ayrılabilir Gauss (yarıçapa göre ölçek seç: ≤ 8 px tam, ≤ 24 px 1/2, üstü 1/4 — geçiş ölçeği sabit olduğundan iki geçiş zinciri yerine
   tek zincir + yarıçapa göre uyarlanmış ağırlıklar da olur; seçimini yaz). radius (`@unit px`, 0–80, 12). radius = 0 → kare bayt bayt aynı.
Her efektin kodunda formülün GÖZLE ne yaptığı Türkçe yorumla anlatılsın (öğrenci shader bilmiyor): "eşik = yalnız beyaza yakın yerler parlar", "küçük dokuda bulanıklaştırmak = ucuz geniş hale", "neden lineer ışık".

## Okunacak dosyalar (yalnızca bunlar + gerektikçe çağrılanlar)
- MyProject.Effects\EffectChain.cs, EffectCompiler.cs, CompiledEffect.cs, EffectDescriptor.cs, EffectMeta.cs, EffectParam.cs, RenderTarget.cs, LinearBlend.cs, BuiltInEffects.cs, EffectHandles.cs
- MyProject.Effects\BuiltIn\_prelude.sksl, lightleak.sksl (ışık + lineer örneği), zoomblur.sksl (ağır bulanıklık örneği), vignette.sksl
- MyProject.Engine\Render\EffectTrial.cs, EffectCache.cs, EffectInstanceFactory.cs
- docs\EFEKT_YAZMA.md (§3, §4, §6, §9, §12, §13)
- tools\EffectsSandbox\Program.cs (hız kapısı, HeavyByDesign, altın kare düzeni), tools\RenderSandbox\Program.cs (altın kare deseni)

## DOKUNMA
- _DALGA_D1_ORTAK.txt'teki sahiplik dışı her şey; özellikle MyProject.Effects\EnvelopeSpec.cs (G65'in), MyProject.Engine\Commands\, Compositor.cs, tools\vfxcli\, tools\vfxmcp\, MyProject.UI\.
- Mevcut 47 efektin .sksl dosyaları (bu görevde hiçbiri değişmez); güvenlik kodu; _PLANLAMA\ (yalnız bu dosyanın WORKER RAPORU); git commit ATMA.

## Hedef değerler (sayılı)
- Hız (CPU, 1080p, EffectsSandbox ölçümü, "paralel yükte" işaretle): glow varsayılan ≤ 60 ms/kare, radius 120 ≤ 100 ms; lightrays varsayılan ≤ 80 ms; gaussblur 12 px ≤ 60 ms, 80 px ≤ 100 ms.
  Hiçbiri HeavyByDesign'a girmez. Aşan varsa örnek sayısını/ölçeği düşür, kalite kararını raporda yaz.
- Ara doku belleği: glow 1080p'de toplam ≤ 1080p karenin %40'ı (1/2 + 2×1/4 + 2×1/8 ≈ %39).
- Görsel (sentetik test karesi: siyah zemin + ortada 40 px yarıçaplı beyaz disk + köşede %50 gri kare, 1080p):
  glow varsayılan → diskin 100 px dışında parlaklık > 0 ve < diskin kendisi; %50 gri karede (eşik 0.7 altında) parıltı YOK (kenarından 50 px uzakta değişim ≤ 2/255).
  gaussblur 12 px → diskin kenar geçişi (10%→90%) genişliği 12 px'e göre 15–35 px. lightrays → ışınlar merkezden dışa, disk ile merkez arası çizgide parlaklık artar.
- Belirlenimlilik: aynı girdi → bayt bayt aynı (iki koşu). CPU vs GPU (GPU varsa): ortalama mutlak fark ≤ 2/255 (G54 eşiği neyse onu kullan).
- Çözünürlükten bağımsızlık: 480p ile 1080p çıktısı aynı boyuta ölçeklenince ortalama fark ≤ 3/255 (`@unit px` doğru çalışıyor mu — K-018 testi deseni).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] 47 eski efekt + bütün eski altın kareler DEĞİŞMEDEN GEÇTİ (EffectsSandbox + RenderSandbox)
- [ ] EffectsSandbox (Program.G58.cs): biçim ayrıştırma (geçerli + 6 hatalı dosya: bilinmeyen in, ileri başvuru, yinelenen ad, geçersiz scale, 9 geçiş, çelişen parametre — hepsi anlaşılır hata, doğru satır ve geçiş adı),
      hız kapısı, görsel hedefler, belirlenimlilik, etkisizken ara geçiş çalışmıyor (sayaçla), bilerek-boz (ör. eşik 0 ile gri karede parıltı ÇIKMALI)
- [ ] RenderSandbox: g58_glow.png, g58_lightrays.png, g58_gaussblur.png altın kareleri (yeni)
- [ ] `vfxcli check-effect` çok geçişli bir dosyada geçerli JSON + ağırlık ölçümü veriyor (EffectTrial)
- [ ] docs\EFEKT_YAZMA.md §14 "Çok geçişli efektler": biçim, koordinat kuralı, tam örnek (glow kısaltılmış), maliyet tablosu, LLM kontrol listesine madde; §11 yerleşik listesine 3 efekt
- [ ] check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu ve raporda)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, maddeler ✅/❌, ölçülen hızlar (ms, "paralel yükte"), derleme özeti, `git status --short`,
sorunlar, "Kendi kararım:" listesi, ve öğrenciye 3–6 cümlelik "Ne öğrendik?" (bloom neden küçük dokuda yapılır; ayrılabilir Gauss neden N² yerine 2N örnek; neden lineer ışık).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: eski efektlerin derleme yolu gerçekten değişmedi mi (diff'te tek geçişli dal); geçiş ara dokuları kare başına ayrılıyor mu (bellek); GPU probu çok geçişte her geçiş için mi;
  koordinat kuralı belgede tek cümleyle anlaşılır mı; strict hız ölçümünü boş makinede kendim koşacağım.
- Editörde "Işık" kategorisinde Parıltı görünmeli (katalog otomatik) — öğrenciye ekran görüntüsü.
- Sonra: G59 üretici katman ve G62 ikinci girdi aynı `@pass` / child shader altyapısını kullanır.

---

## WORKER RAPORU

**Sonuç: tamamı bitti, `check.ps1` 14/14 sandbox GEÇTİ** (son tam koşuda paralel G65 koşusu yüzünden 4 sandbox sahte KALDI verdi: RenderSandbox `%TEMP%\RenderSandbox` kilidi (`8b15….mp4`), EditorUiSandbox/SecuritySandbox/VideoSandbox aynı anda ffmpeg/dosya çakışması. Dördü de tek başına yeniden koşuldu: **hepsi TÜM KONTROLLER GEÇTİ** (RenderSandbox, SecuritySandbox, VideoSandbox, EditorUiSandbox 1020 kontrol). Ayrıca ilk iki koşuda derleme, G65'in EngineSandbox'ının DLL kilidi yüzünden kırıldı; süreç bitince yeniden koşuldu.)

### Değişen / yeni dosyalar (hepsi G58 sahipliğinde)
- YENİ `MyProject.Effects\EffectPass.cs` — `// @pass` ayrıştırma + doğrulama (`EffectPassSpec`), bölüm maskeleme.
- `MyProject.Effects\EffectDescriptor.cs` — `Passes`/`IsMultiPass`, ParseParams'ta çok geçişli parametre birleştirme + çelişki hatası, `ToJson` yalnız çok geçişlide `"passes"`.
- `MyProject.Effects\EffectCompiler.cs` — `CompileMulti` (her bölüm ayrı derleme; dosya satırına eşlenen hata + geçiş adı). `@pass` yoksa eski yol AYNEN.
- `MyProject.Effects\CompiledEffect.cs` — geçiş başına tek builder; `IsMultiPass/PassCount`; ölçekli çocuk bağlama (`BindPassChild`). Public API korundu.
- `MyProject.Effects\EffectChain.cs` — ara geçişleri çalıştırma, ara doku havuzu (ölü dokuyu yeniden kullanma), etkisizken atlama, GPU probu geçiş başına, `IntermediatePassesRun`/`PassTextureBytes` tanı alanları.
- `MyProject.Engine\Render\EffectTrial.cs` — `PassCount` + ağırlık metnine "N geçiş" (Check/RenderPreview çok geçişliyi zaten derleyip çalıştırıyor).
- YENİ `BuiltIn\glow.sksl`, `lightrays.sksl`, `gaussblur.sksl`.
- `docs\EFEKT_YAZMA.md` — §14 (biçim, koordinat kuralı, maliyet tablosu, tam örnek, kavramlar), §4 `uPassScale`, §10 iki LLM maddesi, §11 üç efekt.
- Test: YENİ `tools\EffectsSandbox\Program.G58.cs` (62 kontrol, 7 "bilerek-boz"), YENİ `tools\RenderSandbox\Program.G58.cs` + `golden\g58_glow|lightrays|gaussblur.png`.
- Ortak/küçük düzenleme: `EffectsSandbox\Program.cs` (G58 adım satırı + `EFFECTSSANDBOX_ONLY` geliştirme süzgeci + "16 yerleşik efekt" sayımında G58 efektlerini hariç tutan koşul), `EffectsSandbox\Program.G57.cs` ("eski efekt" kümesine G58 efektleri), `RenderSandbox\Program.cs` (G58 çağrısı + ONLY=G58 satırı).

### Maddeler
- ✅ `dotnet build MyProject.sln` 0 hata (check.ps1 içinde).
- ✅ Eski efektler + altın kareler DEĞİŞMEDEN geçti (EffectsSandbox 11 altın kare, RenderSandbox, G57 geri uyum; "eski efektlerde passes yok / ToJson aynı" kontrolü).
- ✅ EffectsSandbox G58: geçerli + hatalı dosyalar (bilinmeyen in, ileri başvuru, yinelenen ad, geçersiz scale, 9 geçiş, çelişen parametre + ek: tür çelişkisi, okuma listesinde olmayan doku, son geçiş scale≠1, SkSL hatası satır+geçiş adı), hız, görsel hedefler, belirlenimlilik, sayaçla "etkisizken ara geçiş yok", bilerek-boz'lar.
- ✅ RenderSandbox altın kareler `g58_glow.png`, `g58_lightrays.png`, `g58_gaussblur.png` (640x360, CPU) + **CPU↔GPU parite (bu makinede GPU var, 3 efekt GPU'da çizildi: ortalama fark 0.003 / 0.002 / 0.062 ≤ 2/255; en büyük 2)**.
- ✅ `vfxcli check-effect` çok geçişli glow'da geçerli JSON + ağırlık veriyor (`estimate1080pMs` 50,3 → "orta"). (G65'in dosyası olan vfxcli'ye dokunmadım; `PassCount` yeni alanı EffectTrialResult'ta, JSON'a G65 isterse ekler.)
- ✅ `docs\EFEKT_YAZMA.md` §14 + §11 + kontrol listesi.
- ✅ check.ps1 14/14 (yukarıdaki açıklamayla).

### Ölçülen hızlar (CPU, 1080p, **paralel yükte**; BM boş makinede strict yeniden ölçer)
| Efekt | ms/kare | Hedef |
|---|---|---|
| glow varsayılan | 53–56 | ≤ 60 ✅ |
| glow yarıçap 120 | 52–54 | ≤ 100 ✅ |
| lightrays varsayılan | 68–74 | ≤ 80 ✅ |
| gaussblur 12 px | 60–64 | ≤ 60 ⚠ sınırda (yüklü makinede 60,2–63,6; kapı yalnız strict'te) |
| gaussblur 80 px | 61–62 | ≤ 100 ✅ |
Ara doku belleği: glow 1080p'de **karenin %32,8'i** (hedef ≤ %40). Çözünürlükten bağımsızlık (540p ↔ 1080p, ortalama fark): glow 0,03 · lightrays 0,14 · gaussblur 0,11 (hedef ≤ 3/255). Görsel: glow diskin 100 px dışında 1/255 (>0 ve disk 255'ten küçük), gri karede değişim 0; gaussblur 12 px kenar geçişi 22,7–23,9 px (hedef 15–35); radius 0 → bayt bayt aynı.

### Sorunlar / BM'ye notlar
- gaussblur 12 px yüklü makinede hedefin 0–3 ms üstünde. Strict boş makinede ölçülmeli; aşarsa zincir A'nın 7 örneği 5'e düşer ya da `down` geçişi atılır.
- vfxcli çıktısında `PassCount` göstermek isterseniz G65 alanı ekler (`EffectTrialResult.PassCount` hazır).
- GPU'da ölü doku yeniden kullanımı yalnız TAM boyutta (SKImage.Subset GPU'da null döndü); CPU'da alt bölge ile. GPU belleği bu yüzden glow'da ≈ %40,6'ya çıkar (CPU %32,8).
- Parametre sırası (arayüzde): çok geçişli efektte parametreler ilk görüldüğü satıra göre sıralanır (glow: Eşik, Yumuşak diz, Yarıçap, Geniş hale, Şiddet, Işık rengi).

### Kendi kararım:
- **Koordinat kuralı = motor ölçekler**: her `uniform shader` çocuğu, çağıran geçişin piksel uzayında okunacak şekilde yerel ölçek matrisiyle bağlanır (aynı boyutta en yakın piksel, farklıysa bilinear). Yazar hep kendi `p`'siyle okur. `uResolution` = geçişin kendi boyutu; yeni standart uniform `uPassScale`; `uScale` tüm geçişlerde karenin h/1080'i (piksel uzunluğu `× uPassScale` ile çevrilir).
- **Biçim ayrıntıları**: ilk `@pass`'tan önceki kısım (üst bilgi/yardımcılar) her geçişe eklenir; her bölüm dosyanın aynısı olarak, öteki bölümlerin satırları boşaltılarak derlenir (satır numarası ücretsiz doğru); `in=image` sessizce yok sayılır; yalnız 1 `@pass` da geçerli; aynı parametre ikinci geçişte işaretsiz (yalın) yeniden bildirilebilir, tam tanım tekrarlanırsa aynı olmalı.
- **Etkisizken**: zarf ≤ 0 ise çok geçişli efekt ara geçişleri hiç çalıştırmaz ve kareyi aynen geçirir (`Copy`); sözleşme "uEnv=0 → kare değişmez".
- **Ara doku havuzu**: çıktı, onu okuyan son geçişten sonra ölür ve dokusu yeniden kullanılır; sığan en BÜYÜK ölü doku seçilir (yoksa bellek kare kare büyüyordu — testle yakalandı).
- **glow**: 7 geçiş (bright 1/2 → Hn,Vn 1/4 → Hw,Vw 1/8 (dar ışımanın üstünden) → halo 1/4 → final). Eşik `smoothstep(threshold±knee)` (çıkarma değil: beyaz disk tam parlar). sigma_dar = 0,5·radius, sigma_geniş = 1,5·radius. Işıma 8 bit kodlu saklanır, final lineerde ekler, `g/(1+0,5g)` tavan, dahili kazanç 2 (kazançsız "Şiddet 1" gözle zor seçiliyordu). Zarf vignette ile aynı (300/5000/300 smooth).
- **lightrays**: parametre adı `length` yerine `rayLength` (SkSL yerleşik `length`, CLAUDE.md tuzağı). 20 örnek (≤ 24), örnek konumu piksel başına `hashI12` ile kaydırılır (halka basamaklarını tanecik yapar; `hashI12` GPU=CPU bire bir — önce `fract(sin..)` benzeri denedim, G54 paritesini bozdu). Işık kaynağı merkez=disk iken huzme diskten dışa; merkez kaydırılırsa disk–merkez arası karanlık, diskin ardı aydınlık ("merkezden dışa" böyle yorumlandı). `rayLength` 0 → ışın yok (0–0,1 arası doğrusal devreye girer).
- **gaussblur**: ölçek geçiş başına sabit olduğundan iki ZİNCİR: A (1/4, sigma ≤ 14 px·uScale, 7 örnek) ve B (1/8, A'nın üstüne, varyanslar toplanır, 9 örnek); kullanılmayan zincir uniform `if` ile hemen çıkar; final `radius*0,75 > 14` ise B'yi, değilse A'yı okur. sigma = 0,75·radius. radius < 4 px'te sonuç kare ile karıştırılır (1/4 dokuda aşırı yumuşatmasın), radius 0 → kare AYNEN. Zarf/şiddet radius'u ölçekler (`radius·uEnv·uIntensity`).
- **Test dosyalarında** mevcut iki satırı (EffectsSandbox `16 yerleşik efekt` sayımı ve G57 "dokunulmayan efektler" kümesi) G58 efektlerini hariç tutacak şekilde değiştirdim (yeni yerleşik efekt eklenince sayım değişiyordu; başka çare yok).
- Ek bulgu: PowerShell/bash'ten kaynak yazmadım; kaynak düzenlemeleri editör araçlarıyla yapıldı (LF korundu).

### `git status --short` (G58'e ait olanlar; ağaçta G65'in değişiklikleri de var)
```
 M MyProject.Effects/CompiledEffect.cs
 M MyProject.Effects/EffectChain.cs
 M MyProject.Effects/EffectCompiler.cs
 M MyProject.Effects/EffectDescriptor.cs
 M MyProject.Engine/Render/EffectTrial.cs
 M docs/EFEKT_YAZMA.md
 M tools/EffectsSandbox/Program.G57.cs
 M tools/EffectsSandbox/Program.cs
 M tools/RenderSandbox/Program.cs
?? MyProject.Effects/BuiltIn/gaussblur.sksl
?? MyProject.Effects/BuiltIn/glow.sksl
?? MyProject.Effects/BuiltIn/lightrays.sksl
?? MyProject.Effects/EffectPass.cs
?? tools/EffectsSandbox/Program.G58.cs
?? tools/RenderSandbox/Program.G58.cs
?? tools/RenderSandbox/golden/g58_{glow,lightrays,gaussblur}.png
```

### Öğrenciye — Ne öğrendik?
Bloom (parıltı) geniş ve yumuşak olduğu için her piksel yüzlerce komşuya bakmak ister; bunu tam boyutta yapmak çok yavaştır, o yüzden parlak kısmı 4–8 kat küçük bir resme çizip orada bulanıklaştırıyoruz: aynı bulanıklık 16–64 kat az piksel işler ve sonuç büyütülürken zaten yumuşak olduğu için fark edilmez. Ayrılabilir Gauss, bulanıklığı "önce yatay, sonra dikey" iki adıma böler: N×N yerine 2N okuma yapılır ama sonuç birebir aynıdır. Işıkları lineer uzayda topluyoruz çünkü videodaki sayılar gamma'lıdır (gerçek ışığın karekökü gibi); onları doğrudan toplamak orta tonları patlatır, kare alıp (lineere açıp) toplayıp karekökle geri kodlamak ise yumuşak ve gerçekçi bir parıltı verir.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G58-b)

**2026-11-20 BM:** ✅ ONAY. BM strict check TEK BAŞINA: 14/14 GEÇTİ (EXIT 0). Hızlar strict'te: glow 52,7 / r120 52,4 · lightrays 72,1 · gaussblur 12 px 59,7 (≤ 60, sınırda ama geçti) / 80 px 59,8 ms/kare.
Altın kareler (g58_*.png) BM gözüyle: glow diskte ince hale, gri karede yok ✅; lightrays diskten dışa yumuşak huzme ✅ (en gösterişlisi, demoya); gaussblur düzgün ✅.
Test sayım satırlarının (16 yerleşik, G57 eski küme) değiştirilmesi kabul. GPU ölü doku yeniden kullanımı yalnız tam boyutta (GPU bellek %40,6) kabul.
Aday küçük iş: vfxcli check-effect JSON'una `passCount` (G65 tarafı); gaussblur 12 px'i 5 örneğe indirip pay açmak (yalnız zayıf makinede sorun olursa).
Sonraki: G59 üretici katman / G62 ikinci girdi bu `@pass` + child shader altyapısını kullanır.
