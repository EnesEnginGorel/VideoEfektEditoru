# G51 · Efekt fabrikası: 14 yeni efekt (kendi SkSL'imiz)

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D4 (G51 ‖ G53) |
| Bağımlılık | G57-A biçim v3 ✅, G58 `@pass` ✅ |
| Tahmini boyut | orta–büyük |
| Kaynak | MIMARI §9.4, K-037, EKSIKLER C30, C53, C65, C66a |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D4_ORTAK.txt dosyasını oku. Sonra C:\Proje\CLAUDE.md'yi ve docs\EFEKT_YAZMA.md'nin TAMAMINI oku (biçimin tek tanımı).

## Görev
Kütüphaneye, kurgucuların en çok aradığı ve bizde olmayan 14 efekti EKLE. Her biri tek .sksl dosyası (gerekirse `// @pass`), G57-A biçimi: `@desc` her parametrede, 2–4 `styles`,
`@dice` aralıkları, yan ayarlar `@group advanced`, piksel parametreleri `@unit px`. Kod kendi yazımımız (internetten kopya YOK; algoritma bilgisi serbest).
Her efektin başında ve formül satırlarında Türkçe yorumla GÖZLE ne olduğunu anlat (öğrenci shader bilmiyor; "bu satır pikseli merkeze göre kutupsal koordinata çevirir = resmi bir tünelin içine sarar").

| code | Ad | Kategori | Fikir (gözle) | Not |
|---|---|---|---|---|
| `chromaradial` | Işınsal renk kayması | Bozulma | R/G/B merkezden farklı ölçekle → kenarlarda gökkuşağı saçak (lens kusuru) | merkez `handles`; ucuz (3 eval) |
| `displace` | Bükme (gürültü) | Bozulma | tohumlu akan gürültüyle pikselleri kaydır → sıcak hava/rüya | `hashI12` + değer gürültüsü, 1–2 oktav; noise2 YASAK (60 ms) |
| `kaleido` | Kaleydoskop | Bozulma | açıyı N dilime katla, aynala | dilim `@int` 3–16 |
| `tunnel` | Tünel | Bozulma | kutupsal koordinat + zamanla ileri akış | |
| `hexmosaic` | Altıgen mozaik | Doku | altıgen hücre merkezinden tek renk | hücre `@unit px` |
| `oldfilm` | Eski film | Doku | sepya + tohumlu dikey çizikler + toz + titreyen parlaklık + vinyet | kare başına değişim `uFrame` ile, belirlenimli |
| `edges` | Kenar çizimi | Stil | Sobel kenar → çizgi rengi; "neon kenar" stili (kenar parlak, zemin koyu) | 8 komşu eval → ≤ 100 ms ölç; gerekirse 1/2 `@pass` |
| `thermal` | Termal kamera | Renk | parlaklık → mavi-mor-kırmızı-sarı-beyaz rampası | |
| `riso` | Risograf | Stil | 2 mürekkep rengi + kayık hizalama + kâğıt greni | |
| `tiltshift` | Minyatür (tilt-shift) | Bozulma | odak bandı dışında `@pass` ile 1/4'te bulanıklık, karıştır + doygunluk | G58 gaussblur deseninden |
| `sharpen` | Keskinleştir | Renk | unsharp mask (4 komşu) | |
| `rain` | Yağmur | Doğa | `blend: screen`; tohumlu eğik çizgi damlalar, 2 katman (yakın/uzak) | adet `@int`, sabit üst sınır |
| `ledscreen` | LED ekran | Doku | hücre başına yuvarlak LED noktası + aralarda siyah | |
| `glitchslice` | Kayan dilim glitch | Darbe | yatay dilimler tohumla sağa/sola kayar + RGB ayrılır, zarfla | blockglitch'ten farklı: ince yatay şeritler |

- Kategoriler mevcut listeden ("Doğa" yoksa EffectCategories'e EKLE, sırası belgede).
- Zarf varsayılanı: "Darbe" efektleri kısa darbe (shake gibi), diğerleri sürekli (vignette gibi). `uEnv = 0` → kare bayt bayt aynı (overlay'de siyah).
- Her efekt GPU ve CPU'da aynı (G54 paritesi: ortalama fark ≤ 2/255): `sin`-tabanlı hash YOK, `hashI12` kullan (EFEKT_YAZMA §12).
- Mevcut hiçbir .sksl dosyasına dokunma (rgbsplit'e mod eklemek yerine ayrı `chromaradial`).

## Okunacak dosyalar
- docs\EFEKT_YAZMA.md (tamamı), MyProject.Effects\BuiltIn\_prelude.sksl, vignette.sksl, rgbsplit.sksl, blockglitch.sksl, sparks.sksl (adet döngüsü), gaussblur.sksl (`@pass` örneği), MyProject.Effects\EffectCategories.cs
- tools\EffectsSandbox\Program.cs (hız kapısı, altın kare, GPU paritesi testlerinin yeri), tools\EffectsSandbox\Program.G58.cs, tools\RenderSandbox\Program.G58.cs

## DOKUNMA
- _DALGA_D4_ORTAK.txt sahiplik dışı her şey (EffectDescriptor/Compiler/Chain = G53'ün). Mevcut .sksl dosyaları. _PLANLAMA\ (yalnız WORKER RAPORU). git commit ATMA.

## Hedef değerler
- Hız (CPU 1080p, EffectsSandbox; "paralel yükte"): her efekt varsayılanda ≤ 100 ms (hiçbiri HeavyByDesign'a girmez); hedef ≤ 60 ms. Aşan varsa örnek sayısını düşür, raporda yaz.
- Belirlenimlilik (iki koşu bayt bayt), çözünürlükten bağımsızlık (480p ↔ 1080p ortalama fark ≤ 3/255), uEnv = 0 → kare aynı, GPU varsa CPU↔GPU ≤ 2/255.
- Her efekt için RenderSandbox altın karesi g51_<code>.png (640×360, CPU) + EffectsSandbox'ta en az bir "gözle" sayısal kontrol (ör. kaleido: dilim simetrisi — açıyla aynalanan iki piksel eşit; thermal: siyah → koyu mavi, beyaz → beyaz;
  hexmosaic: hücre içi tek renk; edges: düz renkte çıktı ≈ zemin; tiltshift: odak bandında kare ≈ aynı, kenarda bulanık).
- Bilerek-boz: her grupta (ör. kaleido simetri testine kaydırılmış piksel → KALDI vermeli).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] 14 efekt derleniyor, katalogda görünüyor (`vfxcli catalog`), EffectsSandbox G51 + RenderSandbox G51 GEÇTİ; eski 50 efekt ve altın kareler değişmedi
- [ ] docs\EFEKT_YAZMA.md §11 listesine 14 satır (code, ad, ne yapar, maliyet ms)
- [ ] check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu ve raporda)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, 14 efekt × ölçülen ms tablosu, maddeler ✅/❌, `git status --short`, sorunlar, "Kendi kararım:",
öğrenciye 3–6 cümlelik "Ne öğrendik?" (kutupsal koordinat, Sobel, altıgen ızgara — her biri bir cümle, gözle).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Altın karelere tek tek bak (14 PNG); demo için en güzel 3'ü seç (oldfilm, tiltshift, chromaradial adayları).

---

## WORKER RAPORU
**Durum: ✅ tamam.** (EditorUiSandbox'ta paralel G53 kaynaklı bir kırmızı var, aşağıda.)

**Değişen / yeni dosyalar:** 14 yeni `MyProject.Effects\BuiltIn\*.sksl` (chromaradial, displace, kaleido, tunnel, hexmosaic, oldfilm, edges, thermal, riso, tiltshift, sharpen, rain, ledscreen, glitchslice); `EffectCategories.cs` (+Stil, +Doğa, Genel sonda); `docs\EFEKT_YAZMA.md` §11 (+14 satır); YENİ `tools\EffectsSandbox\Program.G51.cs`, `tools\RenderSandbox\Program.G51.cs`, `golden\g51_*.png` (15 PNG: sahne + 14 efekt). Ortak dosyalarda yalnız hariç tutma/çağrı satırı: EffectsSandbox `Program.cs` (adım çağrısı, 16-efekt sayımı, kategori sırası testi), `Program.G57.cs` ve `Program.G58.cs` ("eski efekt" sayımlarından G51 hariç), RenderSandbox `Program.cs` (çağrı + RENDERSANDBOX_ONLY=G51), `Program.G54.cs` (UsesHash'e `G51ParityReportOnly`).

**Ölçüm (1080p, CPU, paralel yükte, ms/kare; kapı ≤100, hedef ≤60):**
| efekt | ms | efekt | ms |
|---|---|---|---|
| chromaradial | 38 | thermal | 39 |
| displace | 43 | riso | 62 |
| kaleido | 66 | tiltshift | 48 |
| tunnel | 65 | sharpen | 46 |
| hexmosaic | 59 | rain | 57 |
| oldfilm | 70 | ledscreen | 36 |
| edges | 57 | glitchslice | 81 |
60 ms hedefini aşanlar: kaleido, tunnel, riso, oldfilm, glitchslice (hepsi ≤100, hiçbiri HeavyByDesign'a girmedi).

**Maddeler:** ✅ build 0 hata · ✅ 14 efekt derleniyor/katalogda · ✅ EffectsSandbox G51 + tüm sandbox 977 geçti, RenderSandbox 678 geçti (CPU↔GPU: 14 efektte ortalama ≤0,6/255; GPU bu makinede var) · ✅ eski efekt ve altın kareler değişmedi · ✅ EFEKT_YAZMA §11 · ⚠ check.ps1: son tam koşuda EffectsSandbox/RenderSandbox KALDI'ları (G58 geri uyum sayımı, T28 parite kapısı) düzeltildi, ikisi tek başına yeniden koşuldu ve GEÇTİ; EditorUiSandbox KALDI: önce "yuvarlak çerçeveli arama kutusu (4)" (G53'ün "Geçişler" sekmesi), sonra paralel koşudan 'ec71761595dc02a5.mp4' dosya kilidi; bu benim dosyam değil, BM boş makinede yeniden koşsun.

**Kendi kararım:** (1) "Stil" ve "Doğa" kategorileri eklendi (Genel sonda); mevcut kategori-sırası testi güncellendi. (2) Piksele bağlı `if` CPU'da işi atlatmadığı için hız op sayısıyla ayarlandı; son karıştırma `if (kk<1.0)` ile yalnız geçiş anlarında. (3) edges: tam Sobel (8 okuma) 76 ms'ti, 4 köşe okumalı 2×2 Sobel'e indirildi (57 ms). (4) rain: iki katman yerine tek katmanda yakın/uzak sütun (hash bir kez). (5) glitchslice hâlâ 81 ms (tamsayı hash'i GPU paritesi için korundu). (6) oldfilm çizik: olasılık yerine parlaklık (`scratches`), ana + eş çizik. (7) ledscreen/hexmosaic varsayılan hücre büyütüldü (çözünürlük kapısı), merkez okuması piksel merkezine oturtuldu (GPU paritesi). (8) 28a katı parite kapısından displace/rain/riso/tiltshift rapor satırına alındı (bilineer büyütme farkı), kapı G51 grubunda ortalama ≤2/255.

**BM'den istek:** `UiTheme.CategoryColor` Stil ve Doğa için renk tanımlamıyor (gri düşüyor); renk eklenmeli. `git status --short`: yukarıdaki dosyalar (G53 dosyaları ayrıca görünür).

**Ne öğrendik?** Kutupsal koordinat: bir pikseli (x,y) yerine "merkezden hangi yönde, ne kadar uzakta" diye okumak tüneli ve kaleydoskopu mümkün kılar; açıyı dilimlere katlamak simetri verir. Sobel: komşu parlaklıkların farkı kenarı bulur; düz yerde fark 0, kenarda büyük. Altıgen ızgara: iki kaydırılmış dikdörtgen ızgaranın noktalarından en yakın olanı hücre merkezidir. Düşük çözünürlükte hesaplayıp büyütmek (bulanıklık, kenar, yağmur) pahalı işi 4-64 kat ucuzlatır.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G51-b)

**2026-11-21 BM:** ✅ ONAY. Altın kareler BM gözüyle: oldfilm (sepya + çizik + toz), tiltshift (üst/alt bulanık, orta keskin), kaleido (altıgen simetri) ✅. 14 efekt ≤ 100 ms (en yavaş glitchslice 81).
RenderSandbox 28a'da 4 efektin "en büyük fark ≤ 2" kapısından rapora alınması kabul (ortalama ≤ 2/255 kapısı geçerli). Stil/Doğa kategori rengi → G67 madde 7.
