# G63 · Renk anahtarı / arka plan kaldırma v1

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D6 (G63 ‖ G67-b) |
| Kaynak | MIMARI_ONERI_v2 §9.6, K-042, EKSIKLER |
| Bağımlılık | G57-B (klip blend, alfa), G43 (ikinci video/foto katmanı) ✅ |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D6_ORTAK.txt dosyasını oku (o seni D1 ortak kurallarına yönlendirir). Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev — "Arka planı kaldır": herhangi bir renk zemini saydam yapan renk anahtarı (chroma/luma key)
Öğrenci GLSL'den efekt ekleyebiliyor ama arka plan kaldırma olmadığı için katmanları üst üste koyamıyor. Yeşil perde, mavi perde, kırmızı zemin,
SİYAH zemin (ışık/duman stok videoları), BEYAZ zemin (ürün fotoğrafı) — hepsi aynı efektle kaldırılabilmeli. Anahtar rengi üç yoldan gelir:
(1) renk kutusu, (2) önizlemede damlalıkla tıklama, (3) "Otomatik" = karenin kenar şeridinde en sık görülen renk.

### Mekanizma (BM inceledi — buna göre kur, Compositor/EffectChain'e DOKUNMA)
- Klibin kendi efektleri (`ClipItem.Effects`, komut: `addEffect {effect, clip:"cl_1"}`) Compositor.DrawClip'te klibin kaynak karesine uygulanır, sonra klip tuvale
  SrcOver (ya da klibin blend'i) ile çizilir. EffectChain, `normal` karışımlı ve Mix = 1 olan efektin çıktısını `SKBlendMode.Src` ile yazar → shader'ın döndürdüğü
  ALFA korunur. Yani `colorkey` efekti PREMULTIPLIED renk döndürürse (`half4(c.rgb * a, a)`) klip o pikselde saydam olur ve ALTINDAKİ katman görünür. Motor değişikliği gerekmez.
- Mix < 1 yolunda EffectChain önce girdiyi opak çizip efekti üstüne bindirir → alfa kaybolur. Bunu DEĞİŞTİRME; efektte Mix'i anlamsız say: `Karışım %` < 100 iken
  davranışı raporda yaz, ProjectLint uyarısı ver (aşağıda). Gerekirse "BM'den istek".
- Efekt izine (klip değil, tuvale) konan colorkey tüm tuvali saydam yapar → çıktıda siyah. Bu yüzden arayüz colorkey'i HEP klibe ekler; lint uyarır.

### 1. Efekt: MyProject.Effects\BuiltIn\colorkey.sksl (docs\EFEKT_YAZMA.md biçimi; mevcut bir efekti, ör. tint/duotone, örnek al)
- Üst bilgi: code `colorkey`, ad "Renk Anahtarı (Arka Planı Kaldır)", kategori "Renk", blend normal, zarf: süre boyunca tam (efektin varsayılanı klibin tamamı — mevcut
  `untilEnd`/süre kuralına bak; klibe eklendiğinde klip sonuna kadar sürmeli), `inspiredBy` gerekmez (kendi formülümüz).
- Parametreler (adlar SkSL yerleşikleriyle çakışmasın):
  `keyColor` (@color, varsayılan #00B140 yeşil perde) · `tolerance` "Tolerans" 0–1 vars. 0.25 · `softness` "Kenar yumuşaklığı" 0–1 vars. 0.10 ·
  `spill` "Taşma bastırma" 0–1 vars. 0.5 · `mode` (@choice) "Ayırma": Otomatik · Renk · Parlaklık (vars. Otomatik) ·
  `invert` (@choice Hayır/Evet ya da mevcut bool kalıbı) "Ters çevir" · `view` (@choice) "Görünüm": Sonuç · Maske (siyah-beyaz) · Önce.
- Formül (YCbCr, BT.709; dosyada her satırın GÖZLE ne yaptığını yorumla — öğrenci shader bilmiyor):
  Y = 0.2126R + 0.7152G + 0.0722B; Cb = (B − Y)/1.8556; Cr = (R − Y)/1.5748 (−0.5…0.5).
  Piksel ile anahtar arasında renk farkı dC = |(Cb,Cr) − (Cbk,Crk)|, parlaklık farkı dY = |Y − Yk|.
  Anahtarın doygunluğu s = |(Cbk,Crk)| / 0.5 (0 = gri/siyah/beyaz, 1 = tam doygun). Otomatik modda w = clamp(1 − s·2, 0, 1) (gri zeminde parlaklık baskın):
  d = mix(dC·2, dY, w) [Renk modu w = 0, Parlaklık modu w = 1]. Neden: siyahın/beyazın "tonu" yok, yalnız renk uzaklığı siyah zemini ayıramaz.
  alfa a = smoothstep(tolerance, tolerance + softness + 1e-4, d) (zemin 0, nesne 1); invert ise 1 − a.
  Taşma bastırma (yalnız Renk/Otomatik-doygun): kenara sızan zemin rengini nötrle — pikselin rengini anahtar renginin yönünden uzaklaştır
  (ör. yeşil anahtarda G'yi max(R,B)'ye doğru kıs; genel hâli: (Cb,Cr)'nin anahtar yönündeki bileşenini spill·(1−a) oranında sıfıra çek). Formülü kendin seç, yorumla.
  Görünüm: Maske → half4(a,a,a,1); Önce → girdi; Sonuç → half4(rgb·a, a).
- Hız: 1080p CPU ≤ 30 ms hedef (kapı 100). Tek `image.eval`, gürültü/hash yok.

### 2. Otomatik anahtar rengi: MyProject.Engine\Keying\ (YENİ)
- `KeyColorEstimator.Estimate(byte[] bgra, int w, int h, int stride)` → `KeyColorEstimate { Color (#RRGGBB), Coverage (0–1: kenar şeridinin bu renkte olan oranı), Confidence }`.
  Kenar şeridi = her kenardan kare kısa kenarının %6'sı. Renkleri 5 bit/kanal kovalara (32×32×32) say, en kalabalık kova + komşu 26 kovanın ağırlıklı ortalaması = renk.
  Aynı kare = aynı sonuç (belirlenimli; sıralama eşitliğinde küçük kova dizini kazanır). Coverage < 0.35 → Confidence düşük + uyarı "Kenarda baskın bir zemin rengi yok".
- `KeyColorService` (Engine; UI ve DB bilmez): `EstimateForClip(ProjectDocument doc, string clipId, long atMs)` → klibin EFEKTSİZ kaynak karesini okur
  (mevcut kare okuma yolunu kullan: VideoClipSource/RenderService/ThumbnailRenderer'da ne varsa; foto klibi için görüntü dosyası), Estimate'i çağırır.
  Sonuç `DataResult` benzeri (EngineError kalıbı) — hata: klip yok / medya yok, Türkçe + "bunu mu demek istediniz".
- Komut EKLEME: belge değiştiren iş mevcut komutlarla yapılır (addEffect + setParam, ya da Batch). Servis yalnız rengi hesaplar.
- tools\vfxcli: `vfxcli keycolor <proje> --clip cl_1 [--at 1500]` → JSON {color, coverage, confidence, warning?}; docs\VFXCLI.md'ye satır + örnek akış
  ("keycolor → batch[addEffect colorkey clip, setParam keyColor]"). tools\vfxmcp: `key_color` aracı aynı çıktı; docs\MCP.md + McpSandbox araç sayısı (yalnız EKLE).

### 3. Editör (yazılı düğmeler; öğrenci simge-yalnız düğmeleri bulamıyor)
- LayerInspector (klip/foto seçiliyken): YAZILI düğme **"Arka planı kaldır"**. Tıklanınca TEK geri alma adımı (Batch): klibe `colorkey` efekti eklenir, anahtar rengi
  Otomatik tahminden (oynatma kafasındaki kare; Confidence düşükse yine eklenir, durum çubuğunda/denetçide uyarı metni) ve yeni efekt öğesi seçilir (denetçisi açılır).
  Klipte zaten colorkey varsa düğme metni "Arka plan kaldırıldı — ayarla" olur ve o öğeyi seçer.
- ItemInspector (seçili öğe colorkey iken, parametrelerin üstünde): YAZILI düğmeler **"Damlalık"**, **"Otomatik renk"** ve "Görünüm" seçimi (Sonuç · Maske · Önce;
  parametre zaten otomatik çizilir — ayrıca hızlı erişim olarak SegmentedTabs ya da mevcut @choice kontrolü yeter, kendi kararın).
  Damlalık: önizleme imleci artı/kalem olur, tıklanan noktanın EFEKTSİZ karedeki rengi `setParam keyColor` olur, Esc iptal; ipucu metni "Önizlemede zemine tıklayın".
  (Efektsiz kare: G64 önce/sonra perdesinin kullandığı SkipEffects yolu var; tuval pikseli yeterli — klip en üstteyse onun rengidir. Kararını raporda yaz.)
- PreviewView: yalnız "damlalık modu" EKLE (olay: PickColorRequested / ColorPicked(x01, y01) gibi; mevcut tıklama/gizmo davranışı damlalık kapalıyken bayt aynı).
- EditorForm: yalnız bağlantı (düğme → servis → komut; uzun iş arka planda, UI donmasın). İş mantığı formda yok.
- Altında katman yoksa saydam alan siyah görünür: denetçide tek satır bilgi "Altına video/foto koyun (Medya ekle) — saydam alan şu an siyah görünür".

### 4. ProjectLint (Engine\Analysis\ProjectLint.cs, yalnız EKLE)
- `COLORKEY_ON_TRACK`: colorkey efekt izinde (klipte değil) → "Renk anahtarı tüm tuvali saydam yapar; klibe ekleyin" + öneri.
- `COLORKEY_MIX`: colorkey Mix < 1 → "Karışım % renk anahtarında etkisiz; Tolerans/Yumuşaklık kullanın".
- `COLORKEY_NOTHING_BELOW`: colorkey'li klibin altında, o zaman aralığında başka görüntü klibi yok → bilgi düzeyi.

## Okunacak dosyalar (geniş arama yapma)
- docs\EFEKT_YAZMA.md (biçim, @color/@choice, hız kuralı), MyProject.Effects\BuiltIn\tint.sksl + bir @choice'lu efekt, MyProject.Effects\EffectChain.cs (yalnız OKU: ApplyOne karışım dalları)
- MyProject.Engine\Render\Compositor.cs (yalnız OKU: DrawClip, RunEffects, SkipEffects), VideoClipSource.cs, ThumbnailRenderer.cs, RenderService.cs (kare okuma yolu)
- MyProject.Engine\Commands\EffectCommands.cs (addEffect clip argümanı), Analysis\ProjectLint.cs
- MyProject.UI\Editor\LayerInspector.cs, ItemInspector.cs, PreviewView.cs, EditorForm.cs (ilgili bölümler)
- Test desenleri: tools\EffectsSandbox\Program.G51.cs, tools\RenderSandbox\Program.G57B.cs, tools\EngineSandbox\Program.G67.cs, tools\EditorUiSandbox\Program.G64.cs

## Hedef değerler ve testler (her grupta en az bir "bilerek-boz:")
- EffectsSandbox G63 (sentetik 1920×1080 kareler, kodla üret): (a) yeşil #00B140 zemin + ortada kırmızı daire: zemin alfa ≤ 2/255, daire içi alfa = 255, kenar geçişi
  softness 0.10'da 1–6 px; (b) mavi #0047BB zemin + sarı kare: aynı ölçüt; (c) SİYAH #000000 zemin + beyaz/gri yazı benzeri şerit (Y 0.5): zemin alfa ≤ 2, şerit 255 — Otomatik modda;
  bilerek-boz: aynı siyah karede mode = Renk → şerit ile zemin AYRILAMAMALI (şerit alfası da düşük) — yani parlaklık ağırlığının gerekliliği ölçülür;
  (d) BEYAZ #FFFFFF zemin + koyu nesne (Otomatik) aynı ölçüt; (e) taşma: zemin yeşili %30 karışmış kenar pikselinde spill 1 → G ≤ max(R,B) + 8/255; spill 0 → bastırma yok;
  (f) invert: alfa tersine; view = Maske → opak gri tonlar; (g) hız 1080p CPU ölçümü (strict kapı 100 ms; hedef ≤ 30), HeavyByDesign'a EKLEME.
- EngineSandbox G63: KeyColorEstimator — dört zemin rengi için tahmin hedefe ΔE (ya da kanal başına) ≤ 6/255; kenarı yarı yeşil yarı mavi karede Coverage < 0.6;
  gürültülü zeminde (kodla, sabit tohumlu ±10) yine ≤ 8/255; aynı girdi iki kez → aynı sonuç; bilerek-boz: kenarı rastgele çok renkli karede Confidence düşük + uyarı.
  KeyColorService: video klibinden ve foto klibinden tahmin; olmayan klip → anlaşılır hata + öneri. ProjectLint üç kuralı (her biri iyi/kötü örnekle).
- RenderSandbox G63: iki katmanlı proje (alt: düz renk/desenli foto, üst: yeşil zeminli foto + colorkey) → altın kare `golden\g63_key_composite.png` + maske görünümü
  `g63_key_mask.png`; zeminde alt katman görünür, nesne üstte. ESKİ altın kareler bayt bayt aynı. Belirlenimli: iki render bayt aynı.
- vfxcli/MCP: keycolor JSON şeması testli (McpSandbox'a yalnız EKLE).
- EditorUiSandbox G63 (gerçek fare): klip seç → "Arka planı kaldır" → efekt eklendi + tek geri alma adımı (Ctrl+Z ile tamamen geri döner) → "Damlalık" → önizlemede zemine
  WM_ tıklaması → keyColor o piksel rengi; Esc damlalığı iptal eder (renk değişmez); "Otomatik renk" yeniden hesaplar. PNG: screen_g63_{dark,light}.png
  (denetçi + önizleme, %TEMP%\G63_png\'ye de kopyala) ve maske görünümü bir PNG. Damlalık kapalıyken eski önizleme tıklama/gizmo testleri değişmeden GEÇER.

## DOKUNMA
- _DALGA_D6_ORTAK.txt sahiplik dışı her şey (Export\, ExportPresets, TimelineCommands, Packs\, Transitions\, SegmentedTabs, VideoSandbox = G67-b'nin).
- EffectChain.cs, Compositor.cs, Engine\Model\, EditorSession.cs, giriş/güvenlik kodu. _PLANLAMA\ (yalnız WORKER RAPORU). git commit ATMA.

## Bitti sayılır
- [ ] dotnet build 0 hata; EffectsSandbox/EngineSandbox/RenderSandbox/EditorUiSandbox G63 + McpSandbox GEÇTİ (gerçek fare; kilitliyse BİLGİ), her grupta bilerek-boz
- [ ] Eski altın kareler ve eski testler değişmeden GEÇTİ; colorkey katalogda (vfxcli catalog) ve editörün Efekt listesinde "Renk" altında görünüyor
- [ ] docs\EFEKT_YAZMA.md (colorkey satırı + "Alfa üreten efekt: premultiplied döndür, yalnız klip efekti olarak, Mix 1" kısa bölüm), VFXCLI.md, MCP.md güncel
- [ ] check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu, raporda)

## Bitince
WORKER RAPORU: değişen dosyalar, maddeler ✅/❌, hız ölçümü (paralel yükte), `git status --short`, sorunlar, "Kendi kararım:", "BM'den istek:" (varsa),
öğrenciye 4–6 cümle "Ne öğrendik?" (YCbCr neden; siyah zemin neden parlaklıkla ayrılır; premultiplied alfa nedir; taşma bastırma gözle ne yapar).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Bak: premul doğru mu (kenarda yeşil/siyah hale var mı — PNG'yi büyüt), Mix < 1 davranışı, damlalığın efektsiz kareden okuduğu, Batch tek adım, eski altın kareler.
- GPU önizlemede (SKGLControl) alfa yolu: CPU ile aynı mı? Raporda yoksa BM elle bir kez bakar.
- v2 (yapay zekâ ile kişi ayırma, ONNX) Aralık sonrası; bu görevde YOK.

---

## WORKER RAPORU

**Durum: ✅ uygulandı. check.ps1 çıkış 0 DEĞİL: yalnız EditorUiSandbox KALDI — ekran/fare ortamı yüzünden (aşağıda). Öteki 13 sandbox GEÇTİ.**

**Değişen / yeni dosyalar**
- YENİ `MyProject.Effects\BuiltIn\colorkey.sksl` (csproj'a dokunmak gerekmedi: `BuiltIn\**` gömülü). YENİ `MyProject.Engine\Keying\KeyColorEstimator.cs`, `KeyColorService.cs` (tahmin + damlalık örnekleme `SampleCanvasColor` + ortak JSON `ToJObject`).
- `ProjectLint.cs` (3 kural + `colorkey` ContinuousEffects'e), `toolsfxcli\Program.cs` (+ YENİ `Program.KeyColor.cs`), `toolsfxmcp\VfxTools.Analysis.cs` (`key_color`), `docs\EFEKT_YAZMA.md` (§11 satırı, §7 atıf, YENİ §16), `VFXCLI.md`, `MCP.md`.
- UI: `LayerInspector.cs` ("Arka plan" kartı + yazılı düğme), `ItemInspector.cs` (Damlalık · Otomatik renk · ← Klip ayarlarına dön), `PreviewView.cs` (yalnız damlalık kipi), `EditorForm.cs` (bağlantı, async).
- Testler: YENİ `EffectsSandbox\Program.G63.cs`, `EngineSandbox\Program.G63.cs`, `RenderSandbox\Program.G63.cs` + `golden\g63_key_composite.png`, `g63_key_mask.png`, `McpSandbox\Program.G63.cs`, `EditorUiSandbox\G63Tests.cs`; Program.cs'lere yalnız çağıran satır (McpSandbox: araç sayısı 17→18 + beklenen ad).
- Sahip listesi dışı, zorunlu küçük dokunuş: `EffectsSandbox\Program.G57.cs` ve `Program.cs` — iki ESKİ test "yeni özellik yok / 16 efekt" sayımına `colorkey` istisnası eklendi (colorkey yeni efekt, `@choice` kullanır).

**Maddeler**: motor/Compositor/EffectChain'e dokunulmadı ✅ · colorkey (7 parametre, YCbCr, premultiplied, uEnv/Güç 0 → kare bayt aynı) ✅ · KeyColorEstimator/Service ✅ · vfxcli `keycolor`, MCP `key_color` ✅ · Editör ✅ · Lint 3 kural ✅ · EffectsSandbox G63 40/40 ✅ · EngineSandbox G63 ✅ · RenderSandbox G63 14/14 (GPU paritesi ölçüldü: fark 1/255) ✅ · McpSandbox ✅ · EditorUiSandbox G63 34/34 (gerçek fare; ilk koşuda) ✅ · eski altın kareler değişmedi ✅ · her grupta "bilerek-boz:" ✅ · docs ✅ · catalog'da "Renk" altında ✅.
check.ps1 (2. koşu): EffectsSandbox, EngineSandbox, ExportUi, Library, Mcp, PackUi, PresetUi, Render, Security, ShaderUi, ThemeUi, Timeline, Video GEÇTİ. **EditorUiSandbox KALDI**: gerçek fare/WM_ tıkları artık hiçbir düğmeye ulaşmıyor (G64 "Çalıştır", perde, G60 menüsü VE benim G63 tıkı aynı anda; aynı G63 testi scratch dizininde derlenince 34/34 geçmişti) → ekran kilitli/odak başka pencerede. BİLGİ: BM kilitsiz koşsun. İlk tam koşuda tek KALDI `shake` maliyet rozeti 30.56 ms (< 30 eşiği, paralel yük) idi.

**Hız (paralel yükte, öteki worker çalışırken)**: colorkey 1080p CPU ≈ 65–70 ms/kare (referans tint aynı anda 16 ms). Hedef ≤ 30 TUTMADI, kapı 100'ün altında. Maliyet: tek `image.eval` ≈ 15 ms + CPU'da uniform'a bağlı hesaplar her pikselde tekrarlanıyor (hoist yok). Ölçülen: asgari shader 29 ms; Otomatik mod ağırlığı +10; invert/zarf/alfa +12; taşma bastırma ≈ +17. HeavyByDesign'a EKLENMEDİ. BM boş makinede strict yeniden ölçsün.

**`git status --short`**: yukarıdaki dosyalar (diğerleri G67-b'nin).

**Kendi kararım:**
- Klip efekti zaman çizgisinde/Efekt listesinde seçilemediği için EditorForm'da "klip efekti odağı" var: klip seçili kalır, ItemInspector o efekti gösterir, "← Klip ayarlarına dön" katmana döner.
- Damlalık efektsiz karayı `Compositor.SkipEffects` ile tuvalden okur (≤540 px, arka planda); klip en üstteyse klibin rengidir.
- Arka planı kaldır: efekt `durationMs = min(klip süresi, 60000)`; 60 sn'den uzun klipte uyarı notu. Tahmin hata verirse efekt eklenmez (hata durum çubuğunda).
- Taşma bastırma yalnız baskın kanalı (R/G/B) kısar (yeşil/mavi/kırmızı anahtar), iki kanallı (sarı/camgöbeği) ve gri anahtarda ile "Ters çevir"de kapalı — hız için; spec'teki YCbCr yönü yerine RGB baskın-kanal sınırı (testteki "G ≤ max(R,B)+8" ölçütü bunu ister).
- `Karışım % < 1`: EffectChain'e dokunmadan belgelendi; ölçüldü: zemin yeşil kalır (anahtar etkisiz), Lint `COLORKEY_MIX`.
- "Arka plan" kartı `VisibleSectionTitles`'tan hariç (eski G57-B bölüm listesi testi değişmesin; `BackgroundSectionShown` ayrı).
- Kenar geçişi "1–6 px" ölçütü sert kenarda sağlanamaz (softness 0.10 ≈ yeşil→kırmızıda %7 karışım); 60 px yumuşak kenarlı girdiyle ölçüldü (4 px; softness 0 → 0, 0.3 → 11). Çizgili AA kenar pikselleri (kırmızı-yeşil karışımı) silinemez.
- Gürültülü zeminde kapsama ≥ 0.6 eşiği (26 komşu kova ±10 gürültüyü tam kapsamıyor; renk ≤ 8/255 tutuyor).
- Video testinde ffmpeg renk dönüşümü #00B140'ı ≈ #008138 yapıyor; MCP video testi "yeşil baskın" ile sınanıyor.
- Eski kayıp: `check.ps1` paralel koşuda EffectsSandbox bin DLL'i diğer worker'ca kilitliydi; scratch `-p:OutDir` ile derledim (sonra normal derleme geçti).

**BM'den istek:** (1) EditorUiSandbox'ı kilitsiz ekranda koş (G63 + G64 + G60 tıkları). (2) colorkey hızını boş makinede strict ölç; 30 ms hedefi için motor tarafı "uniform hoist" gerekebilir (EffectChain/EffectCompiler, benim sahibim dışı). (3) GPU önizlemede (SKGLControl) alfa yolu elle bir kez gözle bak (RenderSandbox'ta CPU-GPU farkı 1/255).

**Öğrenciye — Ne öğrendik?** Renk iki parçaya ayrılır: Y (ne kadar açık) ve Cb/Cr (hangi renk); zemin rengine uzaklığa bakınca "tonu" olan renkler (yeşil perde) kolay ayrılır. Siyah ve beyazın tonu yoktur (Cb=Cr=0), o yüzden onları yalnız parlaklık farkı ayırır; siyah zeminde "Renk" kipi hiçbir şey ayıramaz. Premultiplied alfa, rengin alfa ile ÇARPILMIŞ saklanmasıdır: saydam piksel (0,0,0,0) olur ve altındaki katman bozulmadan görünür. Taşma bastırma, nesne kenarına karışan yeşil ışımayı yeşil kanalı diğer iki kanalın büyüğüne kısarak griye/nesne rengine döndürür.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G63-b)

**2026-11-21 BM:** ✅ ONAY (koşullu: EditorUi gerçek fare testleri kilitsiz ekranda yeniden koşulacak). BM strict tek başına (%TEMP%\bm_check_strict_d6.txt): 13 program GEÇTİ;
EditorUiSandbox 13 KALDI, hepsi gerçek fare/WM_ (G64 Çalıştır + perde, G57-B sürükleme, G60 menüsü) — ekran kilitliydi (LogonUI), G63 dahil fare dışı her şey GEÇTİ.
colorkey strict 65,8 ms/kare (hedef 30 tutmadı, kapı 100 GEÇTİ). PNG: yeşil perdeli foto üstte anahtarlandı, alttaki video görünüyor ✅; "Damlalık · Otomatik renk · ← Klip ayarlarına dön" yazılı ✅.
Kabul edilen kararlar: taşma bastırma RGB baskın kanal; Mix < 1 yalnız lint; klip efekti odağı. **G63-b (D7'ye):** (1) zarf hold 60000 + durationMs = min(klip, 60 sn) → klip efektinde "klip sonuna kadar" (untilEnd ya da klip uzunluğu, 60 sn sınırı kalksın);
(2) colorkey hızı ≤ 40 ms (uniform'a bağlı hesapları dallardan çıkar, ölç); (3) GPU önizleme alfa yolu gözle.
