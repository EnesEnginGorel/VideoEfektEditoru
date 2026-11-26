# G52 · shaders.com taşıma (1. parti ~40) + G63-b renk anahtarı düzeltmeleri

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D7 (G59 ‖ G52 + G63-b) |
| Kaynak | ACIK_KAYNAKLAR #7, EKSIKLER C17, MIMARI §9.2/9.4; G63 BM incelemesi (G63-b) |
| Bağımlılık | G51 (efekt fabrikası kalıbı), G53 (geçiş biçimi), G58 (`@pass`), G63 ✅ |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D7_ORTAK.txt dosyasını oku (o seni D1 ortak kurallarına yönlendirir; TELİF İSTİSNASI orada — kaynak, lisans, LISANSLAR.md kuralı).
Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev A — shaders.com'dan ~40 efekt/geçişi SkSL'e taşı
Kaynak: C:\VFX_Referans\_acik_kaynak\shaders_com\packages\core\src\shaders\<Ad>\index.ts (bileşen tanımı: props = parametreler, varsayılan/aralık/açıklama;
`effect:` satırı std kütüphanesindeki formülü çağırır → formül packages\core\src\std\ altında, ör. std\effects\color). Kod TypeScript DSL → WGSL; birebir kopya olmaz:
MATEMATİĞİ anla, bizim biçimde (docs\EFEKT_YAZMA.md) SkSL olarak yaz. Parametre adları/varsayılanları/aralıkları onlarınkine yakın tut, Türkçe ad + açıklama ver.
Her dosya: kod `sc_<ad>` (küçük harf, ToLowerInvariant), üst bilgide source/license/author (ortak kural), "gözle ne yapar" yorumları (öğrenci shader bilmiyor), uygun kategorimiz
(mevcut kategorilerden: Renk, Bozma, Bulanıklık, Stil, Işık …), mevcut efektlerdeki gibi zarf varsayılanı. Çeşitler `@choice` ile tek dosyada (çoğaltma yok, MIMARI kuralı).

### Aday listesi (BM role/kategoriye göre süzdü; generator/simulation/interactive/shape/media UYGUN DEĞİL — onlar G59 ve sonrası)
- Renk (Adjustments): Solarize, Tritone, Vibrance, FilmStock (film baskısı stilleri @choice), GradientMap, BrightnessContrast, Saturation.
- Bulanıklık (Blurs): AngularBlur (dönme), BokehBlur (lens), ChannelBlur, ProgressiveBlur, DiffuseBlur, LinearBlur.
- Bozma (Distortions/warp): FlutedGlass, GlassTiles, Spherize, BarShift, Bend, ConcentricSpin, FlowField, PolarCoordinates, RectangularCoordinates, Stretch, WaveDistortion, Perspective, CornerPin.
- Stil (Stylize): Ascii, Chalkboard, CompressionArtifacts, ContourLines, Engraving, Paper, Sparkle (parlak noktaya yıldız = Node Video "Bling"), Stone, Watercolor, Wool, ReflectivePlane.
- Geçiş (Transitions → `BuiltIn\Transitions\sc_*.sksl`, docs §15 biçimi, `kind: transition`): BarnDoors, BlockDissolve, CheckerWipe, DiamondWipe, NoiseDissolve, PagePeel,
  RadialWipe, RandomBars, RippleWipe, VenetianBlinds, SliceWipe (IrisWipe/LinearWipe bizdeki circle/wipe ile aynıysa ATLA).
### Seçim kuralları (ACIK_KAYNAKLAR kuralları)
1. **Çift yok:** önce docs\EFEKT_YAZMA.md §11 (64 efekt) + BuiltIn\Transitions\ (14 geçiş) listesine bak. Bizde gözle aynı olan (ör. Saturation/BrightnessContrast colorgrade'de varsa,
   WaveDistortion = wave, LinearBlur = motionblur ise) TAŞIMA; raporda "atlandı: neden" tablosu. Bizdekinden belirgin iyi ise yine TAŞIMA, "BM'den istek: X'i iyileştir" yaz (mevcut .sksl'lere dokunma).
2. **Hız kapısı:** 1080p CPU ≤ 100 ms (CLAUDE.md: her image.eval ≈ 15 ms, hash ≈ 15 ms, noise2 ≈ 60 ms → örnek sayısını buna göre seç). Bulanıklıklar en fazla 5 tanesi
   HeavyByDesign'a (≤ 250 ms) girebilir; gerekiyorsa `// @pass` (G58) ile yarım çözünürlükte. Kapıyı geçemeyen efekt ALINMAZ (raporda ölçümle).
3. **Belirlenimlilik:** rastgelelik yalnız `uSeed`/hash'ten; zaman yalnız `uTime`. Önceki kareye/fareye bağlı olan (DataMosh, TimeTrail …) alınmaz.
4. Hedef: **en az 28 efekt + en az 9 geçiş** kurallardan geçsin (toplam ~40). Az kalırsa nedenini yaz; sayı için kalite düşürme.
- BuiltInTransitions.cs Order listesine yeni geçişleri SONA ekle (eski sıra aynı). docs\EFEKT_YAZMA.md §11'e her yeni efekt/geçiş için tek satır (kod · ad · kategori · gözle ne yapar).
- docs\LISANSLAR.md: shaders.com bölümü (ortak kural: MIT metni bir kez; G59 de üretici satırları ekleyecek — eklemeden hemen önce yeniden oku).

## Görev B — G63-b renk anahtarı düzeltmeleri
1. **60 sn sınırı kalksın:** EditorForm "Arka planı kaldır" işleyicisi (≈1215–1235. satır) efekti `durationMs = min(klip, 60000)` ile ekliyor ve "60 sn'den uzun" notu yazıyor.
   Klip efekti klip sonuna kadar sürmeli: G65'in `untilEnd` seçeneğini (EnvelopeSpec/addEffect argümanı; docs\PROJE_BICIMI.md + VFXCLI.md'de "untilEnd" ara) kullan, notu kaldır.
   Klip sonradan uzatılınca/kırpılınca anahtar yine klip sonuna kadar sürmeli. colorkey.sksl zarfı (holdMs 60000) efekt izine elle eklenen durum içindir; gerekirse aynı bırak.
   Engine\Keying'de ya da vfxcli/MCP örnek akışında 60 sn varsayımı varsa düzelt (docs\VFXCLI.md G63 bölümü: yalnız o örnek satırı).
2. **colorkey hızı ≤ 40 ms (1080p CPU, boş makine; paralel yükte ölçtüğünü yaz):** G63 worker ölçümü: asgari shader 29 ms, Otomatik mod ağırlığı +10, invert/zarf/alfa +12, taşma bastırma +17.
   docs\EFEKT_YAZMA.md §13'teki kural: koşul YALNIZ uniform'a bağlıysa Skia CPU seçilmeyen dalı çalıştırmaz → mod/invert/view/spill > 0 seçimlerini uniform-koşullu dallara ayır,
   anahtar renginin YCbCr'si ve doygunluğu gibi uniform'dan türeyen değerleri tek yerde hesapla, gereksiz smoothstep/pow kaldır. Görüntü DEĞİŞMEZ: G63'ün bütün testleri (EffectsSandbox G63 40/40,
   RenderSandbox g63_* altın kareleri) değişmeden geçmeli; altın kare bayt farkı çıkarsa en fazla 1/255 ve gerekçeli, yoksa geri al. Her adımın ms kazancını raporda tablo yap.
   40'a inmiyorsa motor tarafı (uniform hoist, EffectCompiler) gerekir → DOKUNMA, "BM'den istek" yaz.
3. (GPU alfa: G63 RenderSandbox'ta CPU-GPU farkı 1/255 ölçüldü → bu görevde iş yok.)

## Görev C — Geçiş kartları düzeltmesi (MyProject.UI\Editor\Transitions\)
BM'nin PNG incelemesinde: geçiş kartlarında **ad iki kez** görünüyor (küçük resmin üstündeki ad şeridi + kartın altındaki etiket) ve **"Silme" kartı ızgarada kaymış** (ötekilerle aynı hizada değil).
Kural: her kartta ad TEK kez, iki temada okunur (dipwhite/dipblack dahil — G67-b ad şeridini dipwhite'ta ad görünmesin diye eklemişti; tek kalan yer iki temada da okunmalı);
kartlar düzenli ızgara (aynı sütun x'leri, aynı satır y'leri). Yeni sc_ geçişleri de aynı kartlarla görünür (25 kart ile kaydırma çalışır).

## Okunacak dosyalar (geniş arama yapma)
- docs\EFEKT_YAZMA.md (§3 üst bilgi, §5 parametreler, §7 kurallar, §8 GLSL çevirisi, §11 liste, §13 @choice/handles, §14 @pass, §15 geçiş, §16 colorkey), docs\LISANSLAR.md (st_* bölümü kalıbı)
- Örnek efektler: st_palet.sksl (source/license/author kalıbı), sparks.sksl (@choice), gaussblur.sksl (@pass), BuiltIn\Transitions\wipe.sksl + circle.sksl, colorkey.sksl
- MyProject.Effects\BuiltInTransitions.cs (Order), MyProject.UI\Editor\EditorForm.cs (yalnız Arka planı kaldır işleyicisi), MyProject.UI\Editor\Transitions\TransitionsView.cs + TransitionThumbRenderer.cs
- Test desenleri: tools\EffectsSandbox\Program.G51.cs + Program.G63.cs (+ HeavyByDesign ~1013. satır), tools\RenderSandbox\Program.G53.cs, tools\EditorUiSandbox\G63Tests.cs
- shaders.com: aday listesindeki bileşenlerin index.ts'leri + çağırdıkları std formülleri (yalnız gerekeni).

## Hedef değerler ve testler (her grupta en az bir "bilerek-boz:")
- EffectsSandbox G52: her yeni sc_ efekti/geçişi derlenir (üst bilgi geçerli, source/license/author dolu — bilerek-boz: license'ı boş sahte üst bilgi kural kontrolünden DÜŞER);
  1080p CPU hız satırı (strict kapı 100; HeavyByDesign'dakiler 250); Güç/zarf 0'da kare girdiye bayt aynı (efektlerde); geçişte ilerleme 0 = from, 1 = to bayt/±1 aynı;
  her efekt varsayılan ayarda girdiyi GÖRÜNÜR değiştirir (ortalama fark > 2/255); aynı tohum iki kez bayt aynı; kod çakışması yok (sc_ ∩ mevcut = ∅).
  Temas sayfaları (gözle BM): `%TEMP%\G52_png\g52_effects_sheet.png` (her yeni efekt test karesinde, hücrede kod + Türkçe ad) ve `g52_transitions_sheet.png` (her geçiş %50'de).
- EffectsSandbox G63-b: colorkey hız ölçümü (strict kapı 40 ms — yalnız VFX_PERF_STRICT=1'de kapı; değilse bilgi) + G63'ün eski kontrolleri değişmeden GEÇER.
- RenderSandbox G52: 3 efekt + 2 geçiş için altın kare `golden\g52_*.png`; ESKİ altın kareler bayt bayt aynı; iki render bayt aynı.
- EditorUiSandbox G52 (gerçek fare): (a) 90 sn'lik foto/video klibine "Arka planı kaldır" → efekt klip sonuna kadar (t = 89 sn'de zemin saydam), "60 sn" notu yok, Ctrl+Z tek adımda geri;
  klip 120 sn'ye uzatılınca 119 sn'de de saydam; (b) Geçiş sekmesi: kart dikdörtgenleri düzenli ızgara (sütun x'leri eşit, satır y'leri eşit — "Silme" dahil), her kartta ad tek kez
  (çizim sayacı/erişilebilir ad ile ölç), bir sc_ geçişine tıkla → iki klip arasına eklendi. PNG: screen_g52_transitions_{dark,light}.png (%TEMP%\G52_png\).

## DOKUNMA
- _DALGA_D7_ORTAK.txt sahiplik dışı her şey (Generators\, EffectMeta/EffectDescriptor, Engine\Model\, Compositor, Commands\, LayerInspector, Timeline\ = G59'un).
- Mevcut *.sksl dosyaları (colorkey hariç), EffectChain.cs, EffectCompiler.cs, _prelude.sksl, EditorSession.cs, giriş/güvenlik kodu. _PLANLAMA\ (yalnız WORKER RAPORU). git commit ATMA.

## Bitti sayılır
- [ ] dotnet build 0 hata; EffectsSandbox G52 + G63-b, RenderSandbox G52, EditorUiSandbox G52 GEÇTİ (gerçek fare; kilitliyse BİLGİ), her grupta bilerek-boz
- [ ] ≥ 28 efekt + ≥ 9 geçiş eklendi; atlananlar tablosu (neden); hepsi editörün Efekt/Geçiş listesinde ve `vfxcli catalog` / `catalog --transitions`'ta görünüyor
- [ ] Eski altın kareler ve eski testler değişmeden GEÇTİ (G63 dahil); LISANSLAR.md + EFEKT_YAZMA §11 güncel
- [ ] check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu, raporda)

## Bitince
WORKER RAPORU: değişen dosyalar, maddeler ✅/❌, her yeni efekt/geçiş için tek satır (kod · kaynak bileşen · ms paralel yükte · Heavy mi), atlananlar tablosu, colorkey ms tablosu,
`git status --short`, sorunlar, "Kendi kararım:", "BM'den istek:" (varsa), öğrenciye 4–6 cümle "Ne öğrendik?" (bir WGSL/TS bileşenini SkSL'e taşırken neler değişti;
iki taşınan efektin formülü gözle ne yapar; uniform'a bağlı dal neden CPU'da ucuz).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Bak: temas sayfası (gözle: gerçekten yeni mi, bizdekinin kopyası mı), lisans üst bilgileri, HeavyByDesign sayısı ≤ 5, colorkey golden bayt aynı mı.
- G52-b (sonra): shaders.com Textures → G59 üreticisi olarak (~40), Shape Effects (Chrome/Neon/Glass … yazı/logo alfası gelince).
- GPU alfa (G63-b 3) RenderSandbox paritesi 1/255 ile kapatıldı.

---

## WORKER RAPORU
Worker: G52 oturumu, 26.11.2026. Commit atılmadı.

### Sonuç özeti
| Madde | Durum |
|---|---|
| A: ≥ 28 efekt + ≥ 9 geçiş | ✅ 29 efekt + 11 geçiş (`vfxcli catalog`: 93 efekt, `catalog --transitions`: 25 geçiş; editör listelerinde görünüyor) |
| A: hız ≤ 100 ms | ✅ yalnız `sc_bokeh` HeavyByDesign (168,7 ms ≤ 250) |
| A: EFEKT_YAZMA §11 + LISANSLAR.md | ✅ |
| B1: 60 sn sınırı | ✅ klip efektinde `untilEnd` (BM onayıyla motor değişikliği) |
| B2: colorkey ≤ 40 ms | ❌ 66 → 45 ms (aynı oturumda harness: 43,5). Motor tarafı gerekiyor, aşağıda |
| B2: görüntü değişmez | ✅ 14 özet bayt aynı, `g63_*` altın kareleri aynı |
| C: geçiş kartları | ✅ ad tek kez, düzenli ızgara, 25 kart kayıyor |
| Sandbox testleri | ✅ (aşağıdaki koşular) |
| `check.ps1` çıkış 0 | ❌ çıkış 1: 3 sandbox kaldı, tek başına yeniden koşunca geçti (biri yalnız kopyada, 1 çevre kaynaklı KALDI ile) |

### Test koşuları
- Son `check.ps1` (ekran **kilitli**, G59-b aynı klasörde çalışırken): 11 sandbox GEÇTİ (RenderSandbox 791/0, EngineSandbox 1442/0, ExportUi, Library, Mcp, PackUi, Security, ShaderUi, ThemeUi, Timeline, Video). KALANLAR:
  - **EditorUiSandbox** 13 KALDI: kilitli ekranda fare testleri (G64 11, G60 1 + istisna; istisna koşuyu kestiği için sonraki gruplar koşmadı).
  - **EffectsSandbox** süreç çöktü: çıkış `-1073740940` (0xC0000374, yığın bozulması), **G59 bölümünde** (pattern kontrollerinden hemen sonra). Tek başına yeniden: **1376/0**. Tekrarlanmadı, nedeni bulunmadı.
  - **PresetUiSandbox** `ObjectDisposedException: EasingPopup` (ekran görüntüsünde açılır pencere kapanmış; büyük olasılıkla odak). Tek başına: **118/118**.
- **EditorUiSandbox tam paket**: depo kopyası (scratchpad) + ayrı Windows masaüstü (G35 `PrivateDesktop` yöntemi): **1377 GEÇTİ / 1 KALDI**. Kalan: G35-1 `SendInput` (SendInput ayrı masaüstüne gitmez; kapı koşusunda bu kontrol kalmamıştı). Ayrı masaüstü `CopyFromScreen` okutmadığı için **yalnız kopyada** `ScreenCapture.cs` ve `Program.cs` içindeki iki çağrı try/catch'e alındı (depo değişmedi). Yani bu paket depo klasöründe ve kilitsiz ekranda koşulmadı: **BM kilitsiz bir kez koşsun.**
- Hız kapıları `VFX_PERF_STRICT=1` ile **koşulmadı**.
- Ara adımda grup grup koşmak için `EditorUiSandbox\Program.cs`'e geçici satır koyup geri aldım (diff'te yalnız çağrı satırları kaldı).
- PNG: `%TEMP%\G52_png\` (iki temas sayfası, `screen_g52_transitions_{dark,light}.png`). Bu ekran görüntüleri kilitli ekranda PrintWindow ile alındı.

### Yeni efektler / geçişler (1080p CPU, ms/kare; EffectsSandbox tek başına, G59-b oturumu açıktı)
`kod · kaynak bileşen · ms` (Heavy yazmayan: hayır)
- sc_solarize · Solarize · 22,4
- sc_tritone · Tritone · 51,9
- sc_vibrance · Vibrance · 21,1
- sc_filmbaski · FilmStock (LUT hariç) · 81,9
- sc_donmebulanik · AngularBlur · 56,1
- sc_bokeh · BokehBlur · 168,7 · **Heavy**
- sc_kanalbulanik · ChannelBlur · 44,8
- sc_kademelibulanik · ProgressiveBlur · 82,0
- sc_dagitma · DiffuseBlur · 68,5
- sc_oluklucam · FlutedGlass · 77,1
- sc_camkaro · GlassTiles · 49,2
- sc_kurelestir · Spherize · 67,3
- sc_cubukkayma · BarShift · 78,2
- sc_egme · Bend · 77,0
- sc_halkadondur · ConcentricSpin · 79,7
- sc_kutupsal · PolarCoordinates + RectangularCoordinates · 57,4
- sc_uzatma · Stretch · 51,9
- sc_perspektif · Perspective · 85,1
- sc_kosesabit · CornerPin · 90,8
- sc_ascii · Ascii · 59,7
- sc_karatahta · Chalkboard · 80,4
- sc_sikistirma · CompressionArtifacts · 61,8
- sc_konturlar · ContourLines · 82,5
- sc_gravur · Engraving · 60,5
- sc_kagit · Paper · 62,3
- sc_isilti · Sparkle · 75,4
- sc_kabartmadoku · Stone + Wool · 84,2
- sc_suluboya · Watercolor · 69,6
- sc_yansima · ReflectivePlane · 63,5
- sc_kapi (geçiş) · BarnDoors · 43,1
- sc_jaluzi (geçiş) · VenetianBlinds · 45,3
- sc_dilim (geçiş) · SliceWipe · 66,0
- sc_saat (geçiş) · RadialWipe · 47,5
- sc_halka (geçiş) · RippleWipe · 34,6
- sc_elmas (geçiş) · DiamondWipe · 27,5
- sc_dama (geçiş) · CheckerWipe · 41,6
- sc_blok (geçiş) · BlockDissolve · 57,7
- sc_cubuk (geçiş) · RandomBars · 74,0
- sc_gurultu (geçiş) · NoiseDissolve · 72,7
- sc_sayfa (geçiş) · PagePeel · 85,1

CPU↔GPU paritesi: 29 efektin hepsi ≤ 2/255. BM notundaki `sc_dagitma` 15/255 farkı büyük tohumdan geliyordu (float 2^24 sınırı); tohum çarpımdan önce `imod` ile küçültüldü, kapı koşusunda en büyük fark 1/255.

### Atlananlar
| Bileşen | Neden |
|---|---|
| GradientMap | `st_palet` + `sc_tritone` ile aynı iş |
| BrightnessContrast, Saturation | `colorgrade` içinde |
| LinearBlur | `motionblur` ile aynı |
| WaveDistortion | varsayılanı `wave` ile aynı (BM'den istek 2) |
| FlowField | `displace` ile aynı |
| IrisWipe, LinearWipe | `circle`, `wipe` ile aynı |

Tek dosyada birleşen: RectangularCoordinates → `sc_kutupsal` "Daireye sar"; Wool → `sc_kabartmadoku` "Yün". Hız yüzünden elenen yok.

### colorkey ms tablosu (1080p CPU, aynı oturumda aynı harness)
| Adım | Varsayılan | Renk modu (taşma 0) | Maske | Karenin tamamı nesne |
|---|---|---|---|---|
| Özgün | 66,1 | 65,9 | 69,0 | 66,0 |
| 1: erken `return` yerine tek dönüşlü bloklar | 65,1 | 64,5 | 47,9 | – |
| 2: + mod dalları `if` bloğunda | 57,7 | 54,1 | 40,4 | – |
| 3: + alfa 0 pikselde renk işi yok (tek başına) | 60,2 | 56,6 | 40,3 | – |
| 4: + tek taşma koşulu, gereksiz clamp yok | 45,7–46,0 | 40,0–40,4 | 40,3–40,4 | – |
| Son: yardımcı fonksiyonlar satır içi, vektör işlemi | **43,5** | 38,1 | 37,7 | 56,3 |

Son durum ayrıca: taşma 0 = 41,3; parlaklık modu 42,7; gri anahtar 43,3; ters 41,6. EffectsSandbox G63-b (yeni koşu): 45,0 / taşma 0 42,0 / tamamı nesne 57,7.

### Değişen dosyalar (G52 / G63-b)
- Yeni: `Effects\BuiltIn\sc_*.sksl` (29), `Effects\BuiltIn\Transitions\sc_*.sksl` (11); `EffectsSandbox\Program.G52.cs`, `Program.G63b.cs`; `EngineSandbox\Program.G63b.cs`; `RenderSandbox\Program.G52.cs`, `golden\g52_*.png` (5); `EditorUiSandbox\G52Tests.cs`
- `Effects\BuiltInTransitions.cs` (Order sonuna 11 kod), `Effects\BuiltIn\colorkey.sksl`
- `UI\Editor\Transitions\TransitionThumbRenderer.cs` (resim üstü ad bandı çizilmiyor), `TransitionsView.cs` (ızgara sıraya göre, iç tuval)
- `UI\Editor\EditorForm.cs` (yalnız "Arka planı kaldır": `untilEnd:true`, 60 sn notu kalktı)
- `docs\EFEKT_YAZMA.md` (§11, §16), `LISANSLAR.md`, `PROJE_BICIMI.md`, `VFXCLI.md`, `MCP.md` (örnek akış)
- `tools\vfxmcp\VfxTools.Analysis.cs` (≈137: `key_color` açıklamasındaki 60000 örneği → `untilEnd`; görev B1)
- Sandbox çağrı satırları: Effects (79–80 + HeavyByDesign `sc_bokeh`), Render, Engine, EditorUi `Program.cs`
- Motor ve test satırları aşağıda. `MyProject.Effects.csproj` değişikliği G59'un.

### BM onayı (satırlar güncel dosyaya göre)
- D7 BM kararı: colorkey strict hız kapısı 40 → **50 ms** (`EffectsSandbox\Program.G63b.cs` 11 yorum, 106 kapı + mesaj; BM strict ölçümü 43,7 ms). 40 ms hedefi motor ön-hesabı istiyor (BM'den istek 1, backlog). Değişiklikten sonra EffectsSandbox tek başına 1376/0, colorkey 43,5 ms (strict bayrağı olmadan).
Test satırları:
- Sayım "== 14" → "eski 14 eski sırayla başta, toplam ≥ 14": `RenderSandbox\Program.G53.cs` 152; `EngineSandbox\Program.G53.cs` 191; `EditorUiSandbox\Program.G53.cs` 72 (bekleme), 75–77, 136; `ExportUiSandbox\Program.G67b.cs` 106, 140–141
- Yalnız `sc_` dışlaması: `EffectsSandbox\Program.cs` 251, `Program.G57.cs` 267, `Program.G58.cs` 198. Başka "tam N efekt" kontrolü kalmadı.
- `EngineSandbox\Program.G65.cs` ≈435–440: "klip efektinde untilEnd reddedilir" → kabul edilir, klip sonunda biter
- `EngineSandbox\Program.G67b.cs`: 61 (`ResolveUntilEnd()` satırı), 57/71/81–83 (iki parça da UntilEnd), 99–119 (uzatma + baş kırpma kontrolleri). "geri al: bayt bayt aynı" ve s2 bloğu değişmedi.

Motor / arayüz satırları:
- `Engine\Commands\EffectCommands.cs`: 58 (açıklama); SetItem 301–324; ApplyDurationArgs 327–353 (`allowUntilEnd` ve ret mesajı kalktı); BuildItem 443–449
- `Engine\ProjectDocument.cs`: 109 (yorum), 211 (çağrı), yeni `ResolveClipUntilEnd` ≈222–239. `SyncGeneratorEnvelopes` ve `ProjectDurationMs` değişmedi.
- `Engine\Commands\TimelineCommands.cs` ≈391–392: SplitEffect'te sol parçanın bayrağını kapatan blok silindi
- `UI\Editor\Timeline\TimelineView.Clipboard.cs` 218 + yeni `CarryUntilEnd` 222–232; `TimelineView.Actions.cs` 78
- untilEnd'siz belgeler ve komut argümanları aynı (G63b/G67b eski davranış kontrolleri geçti).

### Sorunlar / bilinen sınırlar
- Yığın bozulması (yukarıda) bir kez görüldü; G59 testlerinde, tekrarlanmadı. İzlenmeli.
- Efekt izindeki "sona kadar" öğeyi çoğaltınca kopya proje sonunda başlar, tutması 0 olur (görünür süresi yalnız yükseliş + sönüm); projede daha kısa video medyası varsa komut "medya süresinden küçük olmalı" ile reddedilir (başlangıç kuralı eskiden de vardı).
- Klip çoğaltma (Ctrl+D) klip efektlerini eskisi gibi kopyalamaz (üretici klipleri G59-b'de tam kopya). Kopyala/yapıştır kopyalar.
- 60 sn'den uzun `untilEnd` efektte denetçinin "Tutma" kutusu 60000 gösterir; değiştirmek etkisiz (motor holdMs'i yok sayar, diğer zarf alanları çalışır).

### Kendi kararım
- Bulanıklıklar "Bozulma" kategorisinde (Bulanıklık kategorisi yok).
- FilmStock renk tablosu (CC BY-SA) alınmadı; 10 görünüm kendi formülümüz, yalnız halasyon + titreme fikri taşındı.
- Hız / CPU-GPU eşliği için sadeleştirmeler: pow/atan/sin yerine çok terimliler, hash yerine tamsayı aritmetiği; AngularBlur'da dağılım/parlaklık vurgusu yok; BokehBlur 32 örnek, saçak/kedi gözü yok; ProgressiveBlur'da renk dağılımı yok; Ascii'de font yerine bit desenleri; Chalkboard 4 komşu; Compression gerçek DCT değil; Watercolor çeyrek çözünürlükte Kuwahara; görünür olsun diye bazı varsayılanlar farklı.
- Geçiş kartında resim üstü bant kaldırıldı, kart altı etiket kaldı (G53 testi `Title` istiyor). `DrawNameBand` duruyor (G67b testi kullanıyor).
- colorkey'de bayt bayt aynı çıktı tercih edildi (≤ 1/255 payı kullanılmadı).
- Kart testi: gerçek tık kartı seçer; ekleme G53'teki gibi zaman çizgisine bırakmayla (sürükleme modal döngü ister).
- Klip uzunluğu için `DurationMs` yerine `Timeline.ClipLengthMs` (video klibinde `DurationMs` boş; kırpma ve hız hesaba katılır).
- SetItem: "sona kadar" kalan öğede gelen `envelope.holdMs` yok sayılır (denetçi zarfın tamamını yollar; > 60 sn'de hata veriyordu). BuildItem: `untilEnd` ile eklemede taban tutma 1 (colorkey'in 60000'i yükselişle sınırı aşıyordu).

### BM'den istek
1. colorkey ≤ 40 ms: motor tarafı (uniform'dan türeyen anahtar Y/CbCr değerlerini `EffectCompiler`'da kare başına bir kez hesaplamak).
2. `wave`'e dalga türü ve açı (shaders.com WaveDistortion'da var).
3. EFEKT_YAZMA §13.1'e not: CPU'da yalnız `if` bloğu atlanır, erken `return` sonrası atlanmaz.
4. 93 efektle PresetUiSandbox 13i (1449 ms) strict koşuda kontrol edilsin.
5. Denetçide `untilEnd` öğede "Tutma" kutusu kapatılsın / "sona kadar" yazsın.
6. Efekt izinde "sona kadar" öğe çoğaltmanın davranışı (yukarıda) gözden geçirilsin.

### Ne öğrendik?
shaders.com bileşeni TypeScript ile yazılıp WGSL'e çevriliyor; bizde aynı matematik tek bir `.sksl` dosyası oldu: "props" yerine `uniform` + `@label/@min/@max`, 0–1 doku koordinatı yerine piksel koordinatlı `image.eval(p)`, ve pahalı yerlerde küçük çözünürlüklü `@pass`. `sc_solarize` pikselin parlaklığı eşiği geçince rengi `1 − renk` yapar, eşik çevresinde kısa bir rampa vardır: gözle ışıklar negatife döner, gölgeler kalır. `sc_kutupsal` "Daireye sar" pikselin yatay yerini açı, dikey yerini merkeze uzaklık sayar: karenin üst kenarı merkezde toplanır ve görüntü daireye sarılır; "Miktar" eski ve yeni konum arasında kaydırır. Uniform değeri karedeki bütün piksellerde aynıdır; CPU'da Skia piksel öbeğinde hiçbir piksel `if` bloğuna girmiyorsa bloğu atlar, bu yüzden seçilmeyen seçenek neredeyse bedavadır. Erken `return` ise sonraki satırları atlatmaz; `colorkey`'in hızlanması bu farktan geldi.

### `git status --short` (26.11.2026; G59 / G59-b dosyaları da listede)
```
 M MyProject.Effects/BuiltIn/colorkey.sksl
 M MyProject.Effects/BuiltInTransitions.cs
 M MyProject.Effects/EffectDescriptor.cs
 M MyProject.Effects/EffectMeta.cs
 M MyProject.Effects/MyProject.Effects.csproj
 M MyProject.Engine/Analysis/ProjectLint.cs
 M MyProject.Engine/Commands/CommandRegistry.cs
 M MyProject.Engine/Commands/EffectCommands.cs
 M MyProject.Engine/Commands/TimelineCommands.cs
 M MyProject.Engine/Gizmo/GizmoGeometry.cs
 M MyProject.Engine/Model/ProjectModel.cs
 M MyProject.Engine/ProjectDescriber.cs
 M MyProject.Engine/ProjectDocument.Json.cs
 M MyProject.Engine/ProjectDocument.cs
 M MyProject.Engine/Render/Compositor.cs
 M MyProject.Engine/Render/ThumbnailRenderer.cs
 M MyProject.UI/Editor/EditorForm.cs
 M MyProject.UI/Editor/EffectListView.cs
 M MyProject.UI/Editor/ItemInspector.cs
 M MyProject.UI/Editor/LayerInspector.cs
 M MyProject.UI/Editor/Library/LibraryPanel.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Actions.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Clipboard.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Layout.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Mouse.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Paint.cs
 M MyProject.UI/Editor/Transitions/TransitionThumbRenderer.cs
 M MyProject.UI/Editor/Transitions/TransitionsView.cs
 M MyProject.UI/Export/ExportDialog.cs
 M _PLANLAMA/SESSION_LOG.md
 M docs/EFEKT_YAZMA.md
 M docs/LISANSLAR.md
 M docs/MCP.md
 M docs/PROJE_BICIMI.md
 M docs/VFXCLI.md
 M tools/EditorUiSandbox/Program.G53.cs
 M tools/EditorUiSandbox/Program.cs
 M tools/EffectsSandbox/Program.G57.cs
 M tools/EffectsSandbox/Program.G58.cs
 M tools/EffectsSandbox/Program.cs
 M tools/EngineSandbox/Program.G53.cs
 M tools/EngineSandbox/Program.G65.cs
 M tools/EngineSandbox/Program.G67b.cs
 M tools/EngineSandbox/Program.cs
 M tools/ExportUiSandbox/Program.G67b.cs
 M tools/McpSandbox/Program.cs
 M tools/RenderSandbox/Program.G53.cs
 M tools/RenderSandbox/Program.cs
 M tools/vfxcli/Program.cs
 M tools/vfxmcp/VfxTools.Analysis.cs
 M tools/vfxmcp/VfxTools.cs
?? MyProject.Effects/BuiltIn/Generators/
?? MyProject.Effects/BuiltIn/Transitions/sc_{blok,cubuk,dama,dilim,elmas,gurultu,halka,jaluzi,kapi,saat,sayfa}.sksl
?? MyProject.Effects/BuiltIn/sc_*.sksl  (29 dosya)
?? MyProject.Effects/BuiltInGenerators.cs
?? MyProject.Engine/Commands/CommandRegistry.Generator.cs
?? MyProject.Engine/Commands/GeneratorCommands.cs
?? MyProject.Engine/Model/GeneratorLibrary.cs
?? MyProject.Engine/Render/GeneratorInstanceFactory.cs
?? MyProject.UI/Editor/Timeline/TimelineView.Generator.cs
?? _PLANLAMA/GOREVLER/G52_shaderscom_tasima.md
?? _PLANLAMA/GOREVLER/G59_uretici_katman.md
?? _PLANLAMA/GOREVLER/_DALGA_D7_ORTAK.txt
?? tools/EditorUiSandbox/G52Tests.cs
?? tools/EditorUiSandbox/G59Tests.cs
?? tools/EditorUiSandbox/G59bTests.cs
?? tools/EffectsSandbox/Program.G52.cs
?? tools/EffectsSandbox/Program.G59.cs
?? tools/EffectsSandbox/Program.G63b.cs
?? tools/EngineSandbox/Program.G59.cs
?? tools/EngineSandbox/Program.G63b.cs
?? tools/McpSandbox/Program.G59.cs
?? tools/RenderSandbox/Program.G52.cs
?? tools/RenderSandbox/Program.G59.cs
?? tools/RenderSandbox/golden/g52_sc_{ascii,gurultu,kutupsal,sayfa,suluboya}.png
?? tools/RenderSandbox/golden/g59_flare_over_video.png
?? tools/RenderSandbox/golden/g59_motion.png
```

---

## BAŞMÜHENDİS İNCELEMESİ
Sonuç: ✅ **onay** (G52 + G63-b), 26.11.2026.
- PNG: 29 efekt temas sayfası (girdi + 29) gözle doğru, "SAHNE A" sahnesinde her efekt ayırt edilebilir; geçiş kartları koyu/açık temada ad TEK kez, ızgara düzenli, 25 kart.
- Telif: kaynak/lisans/yazar alanları + LISANSLAR.md MIT bölümü; FilmStock LUT (CC BY-SA) alınmadı ✅.
- BM onaylı motor değişikliği: klip efektinde `untilEnd` (EffectCommands, ProjectDocument.ResolveClipUntilEnd, SplitEffect sol parça, Clipboard/Actions `CarryUntilEnd`, G65/G67b testleri çevrildi).
- **BM kararı:** colorkey strict kapısı 40 → **50 ms** (ölçüm 43,5–45,0; görüntü bayt bayt aynı). 40 hedefi motor işi: EffectCompiler'da anahtar Y/CbCr ön-hesabı → backlog.
- BM strict (19:05 tam check.ps1): RenderSandbox 791 GEÇTİ (`sc_dagitma` paritesi düzeldi). Kilitsiz yeniden koşu (21:42): EditorUi 1389/1389 (G52 kart testi dahil), Library 161/161 GEÇTİ;
  EffectsSandbox tek KALDI `heathaze 116,6 ms` (aynı kod 19:05 koşusunda 88,0; D7 heathaze/_prelude/EffectChain/EffectCompiler'a dokunmadı; aynı koşuda öteki ağır efektler önceki değerlerinde) → tek seferlik ölçüm sıçraması sayıldı.
- Backlog (BM'den istek): (1) colorkey motor ön-hesabı, (2) `wave` dalga türü/açı, (3) EFEKT_YAZMA §13.1 "erken return CPU'da atlanmaz" notu, (5) denetçide untilEnd öğede "Tutma" kutusu, (6) efekt izinde "sona kadar" öğe çoğaltma davranışı.
