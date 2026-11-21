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
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G51-b)
