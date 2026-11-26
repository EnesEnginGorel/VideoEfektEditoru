# G59 · Üretici katman (videosuz, formülle çizilen katman)

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D7 (G59 ‖ G52 + G63-b) |
| Kaynak | MIMARI_ONERI_v2 §9.3-B, §9.5 (K-042), EKSIKLER C49 (3) motion grafik yönü |
| Bağımlılık | G57-B (klip blend), G58 (`// @pass`), G65 (`new --empty`), G43 (görüntü klibi) ✅ |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D7_ORTAK.txt dosyasını oku (o seni D1 ortak kurallarına yönlendirir; telif istisnası da orada). Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev — "Üretici katman": kaynağı video/foto olmayan, matematikle çizilen katman
Öğrenci "video editörü + motion grafik aynı anda" istiyor; asıl ilgisi "matematikten görüntü". Bugün bir efekt yalnız VAR OLAN görüntüyü değiştirebiliyor.
Üretici = boş tuvalde çalışan formül: gradyan, desen, gürültü, plazma, aurora, lens parlaması… Zaman çizgisinde normal bir klip gibi durur (taşınır, kırpılır, bölünür,
dönüşüm/maske/karışım/klip efekti alır), yalnız kaynağı bir dosya değil formüldür. Videosuz boş projede (`vfxcli new --empty`) arka plan olur; videonun üstünde
`screen`/`add` karışımıyla ışık/doku katmanı olur.

### Model (BM kararı — buna göre kur)
- `ClipItem.Generator` (YENİ, `EffectItem`, null = eski klip). Üretici klipte `Media` null, `DurationMs` dolu (görüntü klibi gibi; `IsImage` true kalabilir ya da `IsGenerator`
  ekle — eski kodun görüntü klibi varsaydığı yerleri kontrol et, karar raporda). Generator öğesinin kendi kalıcı kimliği var (`fx_N`, mevcut sayaçtan) → mevcut
  `setParam {item:"fx_7"}`, `animate`, modülatör bağlama, `describe` o öğeyi bulur: `ProjectDocument.AllEffectItems/FindItem/ListOf` ve ilgili aramalara üretici öğeyi EKLE.
- JSON (docs\PROJE_BICIMI.md'ye bölüm EKLE): `{"id":"cl_4","generator":{"id":"fx_7","effect":"gradient","params":{…}},"startMs":0,"durationMs":5000,"blend":"screen", "transform":…}`.
  `media` alanı yazılmaz. **schemaVersion 2 kalır** (isteğe bağlı yeni alan; eski dosyalar bayt bayt aynı yüklenir/kaydedilir). Doğrulama: klipte hem media hem generator,
  ya da ikisi de yok → anlaşılır hata; bilinmeyen üretici kodu → "geçerli üreticiler: …" + Suggest.Hint.
- Üretici öğenin zarfı YOK sayılır (klip boyunca tam güç; G53 geçişlerindeki "sentetik zarf" gibi). Zaman = klibin yerel zamanı (klip başı 0). Karışım varsayılanı: üretici
  dosyasının üst bilgisindeki `blend` (ör. lensflare `screen`, gradient `normal`) → addGenerator klibe bunu yazar.

### Efekt tarafı (MyProject.Effects — yalnız EKLE, eski efektler bayt bayt aynı)
- Üst bilgide `"kind": "generator"` (EffectMeta.GeneratorKind; G53'ün `"transition"` kalıbını örnek al: EffectMeta/EffectDescriptor'daki IsTransition dalları). Kural: üretici
  `image` girdisini OKUMAZ (okursa derleme uyarısı/hatası — kendi kararın, raporda). `// @pass` (G58) kullanabilir.
- YENİ `BuiltInGenerators.cs` (BuiltInTransitions kalıbı: gömülü kaynak `BuiltIn\Generators\`, sıra listesi) + Engine'de çözümleyici (TransitionLibrary/TransitionInstanceFactory kalıbı).
  Kullanıcı üreticisi (user/<code>, `kind: generator`) mevcut kullanıcı efekti yolundan kolayca geliyorsa listeye ekle; zorsa ATLA ve "BM'den istek" yaz.
- docs\EFEKT_YAZMA.md'ye YENİ §17 "Üretici yazma (`kind: generator`)": tam bir küçük örnek (ör. iki renkli doğrusal gradyan) + kurallar + "gözle ne yapar".

### İlk üretici seti (BuiltIn\Generators\, 8 dosya; çeşitler `@choice` ile tek dosyada — çoğaltma yok)
shaders.com'un MIT "Textures" bileşenlerinden (C:\VFX_Referans\_acik_kaynak\shaders_com\packages\core\src\shaders\<Ad>\index.ts; yardımcı formüller
packages\core\src\std\) TAŞI ya da kendin yaz; taşıdıysan source/license/author + LISANSLAR.md (ortak kural). Hepsinde renk parametreleri `@color`, hız/ölçek `@unit` kuralına uygun, "gözle ne yapar" yorumu.
1. `gradient` "Gradyan" — Tür @choice: Doğrusal · Işınsal · Konik · Elmas (LinearGradient/RadialGradient/ConicGradient/DiamondGradient); 2–4 renk (renk sayısı @choice ya da
   kullanılmayan renk kapalı), açı (angleDeg), merkez (tutamak `point` — EFEKT_YAZMA §13 handles), dönme hızı (0 = durağan).
2. `meshgrad` "Akan gradyan" — 4 renk noktası yavaşça dolaşır, yumuşak karışım (MeshGradient/FlowingGradient fikri); hız, yumuşaklık, tohum.
3. `pattern` "Desen" — Tür @choice: Şerit · Dama · Nokta ızgarası · Izgara · Altıgen · Zikzak · Tuğla · Güneş ışınları (Stripes/Checkerboard/DotGrid/Grid/HexGrid/Chevron/BrickPattern/SunBurst);
   iki renk, ölçek (@unit px, 1080p referans), açı, kayma hızı, kenar yumuşaklığı (kenar bir pikselde kırık görünmesin: fwidth yoksa ölçekten türet).
4. `noise` "Gürültü" — Tür @choice: Bulut (fraktal) · Mermer · Hücre (Worley/Voronoi); iki renk, ölçek, oktav (1–4, tamsayı), akış hızı, tohum. HIZ: CLAUDE.md'ye göre `noise2` ≈ 60 ms
   → kendi ucuz değer gürültünü yaz (hash + bilineer), oktav başına ölç; 1080p 4 oktav ≤ 100 ms ŞART, varsayılan 3 oktav ≤ 70 ms hedef.
5. `plasma` "Plazma" — klasik sinüs toplamı plazma (Plasma), palet (kosinüs paleti a+b·cos(2π(c·t+d)), 3 hazır palet @choice + renk), hız, ölçek.
6. `aurora` "Kutup ışığı" — yatay dalgalanan perdeler (Aurora), 2 renk, yoğunluk, hız; varsayılan blend `screen`.
7. `lensflare` "Lens parlaması" — kaynak noktası (tutamak `point`), parlama ekseni tuval merkezinden geçer: ana hale + 4–6 ikincil halka/altıgen + yatay çizgi (anamorfik);
   Stil @choice: Sıcak · Soğuk · Anamorfik mavi · Sade (renk ve öğe sayısı stile göre). Alfasız ışık: SİYAH zemin üstüne toplanır, varsayılan blend `screen` (K-011 ışık overlay kuralı:
   lineer toplama, yumuşak tavan — glow/lightrays'teki kalıba bak). LensFlare bileşeni yalnız fikir/formül kaynağı.
8. `solid` "Düz renk" — tek renk (motion grafikte arka plan); en ucuz üretici, hız ≤ 15 ms.

### Motor (Engine)
- Compositor.DrawClip: `clip.Generator != null` dalı EKLE: kaynak = tuval boyunda (`_w×_h`) saydam hedef üstünde üretici koşturulur (mevcut RunEffects/EffectChain yolunu kullan;
  girdi saydam/siyah), `fitW=_w, fitH=_h`; sonra klip efektleri + dönüşüm + maske + karışım AYNEN eski yoldan. Üretici çıktısı önbelleklenmez (her kare formül) — ama
  parametreleri zamana bağlı değilse (hız 0, animasyon/modülatör yok) aynı kare için yeniden hesaplamamak SERBEST (kendi kararın; belirlenimlilik bozulmasın).
  Video/görüntü projelerinin çıktısı bayt bayt aynı (eski altın kareler).
- Komutlar (YENİ GeneratorCommands.cs + CommandRegistry.Generator.cs; CommandInfo açıklamaları Türkçe, `as` takma adı desteği G65 kalıbıyla):
  `addGenerator {generator, startMs?=oynatma kafası/0, durationMs?=5000, track?, params?, blend?}` → uygun video izine koyar (yer yoksa üstte yeni iz açar; G65 addClip kuralı), sonuç klip + üretici öğe kimliği;
  `setGenerator {clip, generator}` → türü değiştirir, aynı adlı parametreleri korur, uymayanları raporlar. Silme/taşıma/kırpma/bölme/çoğaltma mevcut klip komutlarıyla;
  TimelineCommands bölme/çoğaltma Generator'ı DERİN kopyalar (yeni fx kimliği).
- ThumbnailRenderer: üretici klip için küçük kare (formülden), zaman çizgisi şeridi boş kalmasın.
- ProjectDescriber: "cl_4 · üretici Gradyan (Doğrusal) · 0–5 sn · screen" gibi satır. ProjectLint (yalnız EKLE): `GENERATOR_HIDES_BELOW` — `normal` karışımlı, opaklığı 1,
  tuvali kaplayan üretici en üstte ve altında görüntü klibi varsa bilgi: "alttaki video görünmez; karışımı Ekran/Topla yapın ya da opaklığı düşürün".
- vfxcli: `catalog --generators` (mevcut catalog çıktısı DEĞİŞMEZ) + `describe-effect <kod>` üreticide de çalışır; docs\VFXCLI.md'ye "videosuz motion grafik" örnek akışı
  (`new --empty --aspect 9:16` → batch[addGenerator gradient, addGenerator lensflare, addText] → render). MCP: üretici listesi (mevcut katalog aracına seçenek ya da yeni araç; McpSandbox araç sayısı yalnız EKLE).

### Editör (yazılı düğme; öğrenci simge-yalnız düğmeyi bulamıyor)
- EditorForm düzenleme şeridinde "Medya" ve "Yazı"nın yanına YAZILI **"Üretici ▾"** düğmesi (EditStripButton kalıbı). Açılır listede 8 üretici Türkçe adıyla
  (isteğe bağlı küçük resim). Seçilince oynatma kafasına 5 sn'lik üretici klip eklenir (TEK geri alma adımı), klip seçilir, durum çubuğu: "Gradyan eklendi: sağdaki denetçiden ayarlayın".
  İpucu metni: "Üretici: video gerekmeyen, formülle çizilen katman (gradyan, desen, gürültü, lens parlaması…)".
- LayerInspector (üretici klip seçiliyken): üstte "Üretici" kartı — tür seçimi (açılır liste → setGenerator) ve YAZILI **"Üretici ayarları →"** düğmesi: G63'ün "klip efekti odağı"
  yolu (EditorForm'da var: ItemInspector o EffectItem'ı gösterir, "← Klip ayarlarına dön") ile üretici öğesinin parametreleri açılır. Ses/hız/medya ile ilgili alanlar üretici
  klipte gizli. Dönüşüm, karışım, maske, klip efektleri kartları AYNEN çalışır.
- Zaman çizgisi: üretici klip ayırt edilir (ad etiketi "Gradyan", UiTheme'den bir renk/simge; sabit renk YOK). Sürükle/kırp/böl mevcut davranışla.
- Videosuz projede (ProjectDocument.Videoless) üretici eklemek çalışır; "Medya ekle" olmadan da editör açılabiliyorsa (G65 boş proje) orada da düğme görünür.

## Okunacak dosyalar (geniş arama yapma)
- docs\EFEKT_YAZMA.md (§3, §5, §13 handles/@choice, §14 @pass, §15 geçiş = kind örneği), docs\PROJE_BICIMI.md (klip bölümü)
- MyProject.Effects\EffectMeta.cs, EffectDescriptor.cs (IsTransition dalları), BuiltInTransitions.cs; MyProject.Engine\Model\TransitionLibrary.cs, Render\TransitionInstanceFactory.cs
- MyProject.Engine\Model\ProjectModel.cs (ClipItem), ProjectDocument.cs (FindItem/ListOf/AllEffectItems), ProjectDocument.Json.cs (klip okuma/yazma), ProjectDocument.Videoless.cs
- MyProject.Engine\Render\Compositor.cs (DrawClip, RunEffects, doğrulama ~270. satır), ThumbnailRenderer.cs; Commands\TimelineCommands.cs (bölme), CommandRegistry.Timeline.cs + LayerCommands.cs (addClip kalıbı)
- MyProject.UI\Editor\EditorForm.cs (düzenleme şeridi düğmeleri ~54. satır, Yazı ekle akışı ~830, G63 "klip efekti odağı"), LayerInspector.cs, Timeline\ (klip çizimi)
- glow.sksl/lightrays.sksl (ışık toplama kalıbı), sparks.sksl (@choice + handles), shaders.com: LinearGradient, Stripes, FractalNoise, Plasma, Aurora, LensFlare index.ts
- Test desenleri: tools\EffectsSandbox\Program.G58.cs, tools\EngineSandbox\Program.G63.cs, tools\RenderSandbox\Program.G63.cs, tools\EditorUiSandbox\G63Tests.cs, tools\McpSandbox\Program.G63.cs

## Hedef değerler ve testler (her grupta en az bir "bilerek-boz:")
- EffectsSandbox G59: 8 üretici derlenir, `kind` generator; her biri 1080p CPU ≤ 100 ms (strict kapı; hedefler: solid ≤ 15, gradient/pattern ≤ 40, noise 3 oktav ≤ 70, lensflare ≤ 60);
  HeavyByDesign'a EKLEME. Görüntü ölçütleri (ham pikselde): gradient Doğrusal 0° iki renk #FF0000→#0000FF: sol kenar sütunu ≈ kırmızı, sağ ≈ mavi (kanal ±6/255), orta mor;
  pattern Dama ölçek 120 px: (60,60) ile (180,60) farklı renk, (60,60) ile (300,60) aynı; noise aynı tohum iki kez bayt aynı, farklı tohum farklı; lensflare siyah zeminde
  kaynak noktası en parlak piksel komşuluğunda (±20 px); solid tek renk tam (her piksel aynı). Önizleme ≠ çıktı kontrolü: 540p ile 1080p çıktısı küçültülünce ortalama fark ≤ 3/255
  (çözünürlükten bağımsızlık, `uScale`). bilerek-boz: `image` okuyan sahte üretici → kural yakalar; bilinmeyen kind → anlaşılır hata + "bunu mu demek istediniz".
- EngineSandbox G59: addGenerator / setGenerator / bölme (derin kopya, yeni fx kimliği) / çoğaltma / sil + geri al-yinele; setParam/animate üretici öğesini buluyor;
  JSON gidiş-dönüş bayt aynı; ESKİ proje dosyaları bayt bayt aynı kaydedilir; hem media hem generator → hata; bilinmeyen üretici → Suggest; kod çakışması testi
  (üretici kodları ∩ efekt kodları ∩ geçiş kodları = ∅); describe satırı; lint GENERATOR_HIDES_BELOW iyi/kötü örnek.
- RenderSandbox G59: (a) videosuz 9:16 proje: gradient + pattern(Şerit, multiply) + yazı → altın kare `golden\g59_motion.png`; (b) video + lensflare (screen) → `g59_flare_over_video.png`
  (videonun pikselleri flare'den uzakta değişmemiş, ±2/255); (c) üretici klipte dönüşüm (ölçek 0.5) + maske (elips) + klip efekti (ör. pixelate) çalışıyor; iki render bayt aynı;
  ESKİ altın kareler bayt bayt aynı. vfxcli: `new --empty` + batch[addGenerator…] + render → kare siyah değil.
- EditorUiSandbox G59 (gerçek fare): "Üretici ▾" → "Gradyan" → klip eklendi + tek geri alma adımı (Ctrl+Z tamamen geri) → LayerInspector'da tür değiştir "Desen" →
  "Üretici ayarları →" → ItemInspector'da bir parametreyi değiştir → önizleme değişti → "← Klip ayarlarına dön". PNG: screen_g59_{dark,light}.png (şerit + denetçi + önizleme;
  %TEMP%\G59_png\'ye de kopyala) ve 8 üreticinin 4×2 temas sayfası `g59_generators_sheet.png` (her hücrede Türkçe ad).
- McpSandbox: üretici listesi/ekleme (yalnız EKLE).

## DOKUNMA
- _DALGA_D7_ORTAK.txt sahiplik dışı her şey (BuiltIn\sc_*, Transitions\, colorkey.sksl, Keying\, TransitionsView = G52'nin).
- EffectChain.cs, EffectCompiler.cs, CompiledEffect.cs, _prelude.sksl, mevcut *.sksl, EditorSession.cs, ItemInspector.cs, PreviewView.cs, giriş/güvenlik kodu. _PLANLAMA\ (yalnız WORKER RAPORU). git commit ATMA.

## Bitti sayılır
- [ ] dotnet build 0 hata; EffectsSandbox/EngineSandbox/RenderSandbox/EditorUiSandbox G59 + McpSandbox GEÇTİ (gerçek fare; kilitliyse BİLGİ), her grupta bilerek-boz
- [ ] Eski altın kareler, eski proje JSON'ları ve eski testler değişmeden GEÇTİ; `vfxcli catalog` varsayılan çıktısı değişmedi
- [ ] 8 üretici editörde "Üretici ▾" altında, katalogda `--generators` ile; docs (EFEKT_YAZMA §17, PROJE_BICIMI, VFXCLI, MCP, LISANSLAR) güncel
- [ ] check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu, raporda)

## Bitince
WORKER RAPORU: değişen dosyalar, maddeler ✅/❌, her üreticinin hızı (paralel yükte), `git status --short`, sorunlar, "Kendi kararım:", "BM'den istek:" (varsa),
öğrenciye 4–6 cümle "Ne öğrendik?" (üretici neden girdisiz bir efekttir; gradyanın formülü gözle; değer gürültüsü + oktav nedir; lens parlaması neden ekran karışımıyla toplanır).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Bak: ClipItem.IsImage varsayımı kıran yerler (ses/hız/medya yolları), FindItem genişletmesi eski aramaları değiştiriyor mu, JSON'da `media` yokken eski okuyucu hata yolu.
- Üretici önbelleği (zamandan bağımsızsa) belirlenimliliği bozuyor mu; noise hızı strict'te.
- Sonra (G52-b / D8 ötesi): shaders.com Textures'tan kalan ~40 üretici (Marble, Truchet, Voronoi, Waveform…), ses spektrumu üreticisi (G60 sinyali), şekil katmanı (C49-2).

---

## WORKER RAPORU

**Özet:** G59 üretici katman uygulandı: 8 üretici, motor + komutlar, "Üretici ▾" editör arayüzü, katalog/MCP, testler ve belgeler. Commit atılmadı.

### Maddeler
- ✅ Belge/model: `ClipItem.Generator` (kendi `fx_N` kimliği), JSON (`schemaVersion` 2; eski proje bayt bayt aynı — HEAD motorunun çıktısıyla karşılaştırıldı), ikisi birden / hiçbiri / bilinmeyen üretici hataları.
- ✅ Effects: `"kind":"generator"`, `image` okumak hata, `BuiltInGenerators.cs`, 8 üretici (üçüncü taraf kodu yok, hepsi yeni yazıldı). Kullanıcı üreticisi (`user/<kod>`) da çalışıyor.
- ✅ Engine: Compositor üretici dalı, `addGenerator`/`setGenerator`, böl/kopya derin kopya, küçük resim, `describe`, lint `GENERATOR_HIDES_BELOW`, `catalog --generators`, `describe-effect`, MCP `list_effects {generators:true}` (araç sayısı 18, aynı).
- ✅ Editör: "Üretici ▾" menüsü (8 Türkçe ad, tek geri al adımı), "Üretici" kartı (tür + "Üretici ayarları →" / "← Klip ayarlarına dön"), zaman çizgisinde "✦ Ad" + küçük kareler, videosuz projede çalışıyor.
- ⚠️ "Yazılı düğme": 1280 genişlikte yalnız ✦ simgesi + ipucu (eski beş düğmenin metni korunsun diye); geniş pencerede (testte 1600) "Üretici ▾" yazılı.
- ✅ Testler (tek başına koşuldu): EffectsSandbox G59, EngineSandbox G59, RenderSandbox G59 (41), EditorUiSandbox G59 (38), McpSandbox (142, tümü). Her grupta bilerek-boz var.
- ⚠️ Gerçek fare: ekran KİLİTLİYDİ. G59 tıkları özel bir Windows masaüstündeki çocuk süreçte, gerçek fare mesaj zinciriyle (WM_LBUTTONDOWN/UP) koştu; ekran görüntüleri bu yüzden `DrawToBitmap` ile alındı. **BM kilitsiz bir kez daha koşsun.**
- ✅ Belgeler: EFEKT_YAZMA §17 (örnek shader `check-effect` + `frame` ile denendi), PROJE_BICIMI, VFXCLI (videosuz motion grafik örneği çalıştırıldı), MCP, LISANSLAR.
- ❌ `check.ps1` çıkış kodu **1** (ayrıntı "Sorunlar"da): 9 sandbox geçti, 5 kaldı; kalanlarda G59 kontrolü yok. Derleme 0 hata.

### Görüntüler
`tools\RenderSandbox\golden\g59_motion.png`, `g59_flare_over_video.png`; `%TEMP%\G59_png\`: `screen_g59_dark.png`, `screen_g59_light.png`, `screen_g59_layer_dark.png`, `screen_g59_videoless_dark.png`, `g59_generators_sheet.png`.
(`g59_flare_over_video` videodan çözülen kare içerdiği için bayt bayt değil küçük payla karşılaştırılır: ortalama ≤ 1.)

### Üretici hızları (1080p CPU, ms/kare, paralel yükte)
gradient 38,1 · meshgrad 21,6 · pattern 24,8 · noise 61,0 · plasma 53,7 · aurora 43,5 · lensflare 54,7 · solid 3,9.
En ağır ayarlar: konik 4 renk 44,6 · tuğla 47,0 · güneş ışınları 45,5 · noise 1/2/3/4 oktav 30,3/38,4/50,5/55,6 · mermer 4 oktav 60,5 · hücre 4 oktav 93,1 (hepsi ≤ 100). meshgrad, noise, aurora, lensflare küçük boyutlu geçiş (`@pass`) kullanıyor.

### Değişen dosyalar (yalnız G59)
- Effects: `EffectMeta.cs`, `EffectDescriptor.cs`, `MyProject.Effects.csproj`, yeni `BuiltInGenerators.cs`, `BuiltIn\Generators\*.sksl` (8).
- Engine: yeni `Model\GeneratorLibrary.cs`, `Render\GeneratorInstanceFactory.cs`, `Commands\GeneratorCommands.cs`, `Commands\CommandRegistry.Generator.cs`; `Model\ProjectModel.cs`, `ProjectDocument.cs`, `ProjectDocument.Json.cs`, `Render\Compositor.cs`, `Render\ThumbnailRenderer.cs`, `Commands\TimelineCommands.cs`, `Commands\CommandRegistry.cs` (1 satır), `ProjectDescriber.cs`, `Analysis\ProjectLint.cs`.
- UI: `Editor\EditorForm.cs`, `Editor\LayerInspector.cs`, yeni `Timeline\TimelineView.Generator.cs`, `TimelineView.Paint.cs` / `.Mouse.cs` / `.Layout.cs`.
- Araçlar: `tools\vfxcli\Program.cs`, `tools\vfxmcp\VfxTools.cs`.
- Testler: yeni `Program.G59.cs` (Effects/Engine/Render/Mcp), `EditorUiSandbox\G59Tests.cs`, ilgili `Program.cs` dosyalarına çağrı satırları, `golden\g59_*.png`.
- Belgeler: `docs\EFEKT_YAZMA.md`, `PROJE_BICIMI.md`, `VFXCLI.md`, `MCP.md`, `LISANSLAR.md`.

### `git status --short`
`sc_*.sksl` satırları (40 dosya) ve `BuiltInTransitions.cs` G52'nin; `_PLANLAMA\SESSION_LOG.md` benim değil.
```
 M MyProject.Effects/BuiltInTransitions.cs
 M MyProject.Effects/EffectDescriptor.cs
 M MyProject.Effects/EffectMeta.cs
 M MyProject.Effects/MyProject.Effects.csproj
 M MyProject.Engine/Analysis/ProjectLint.cs
 M MyProject.Engine/Commands/CommandRegistry.cs
 M MyProject.Engine/Commands/TimelineCommands.cs
 M MyProject.Engine/Model/ProjectModel.cs
 M MyProject.Engine/ProjectDescriber.cs
 M MyProject.Engine/ProjectDocument.Json.cs
 M MyProject.Engine/ProjectDocument.cs
 M MyProject.Engine/Render/Compositor.cs
 M MyProject.Engine/Render/ThumbnailRenderer.cs
 M MyProject.UI/Editor/EditorForm.cs
 M MyProject.UI/Editor/LayerInspector.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Layout.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Mouse.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Paint.cs
 M _PLANLAMA/SESSION_LOG.md
 M docs/EFEKT_YAZMA.md
 M docs/LISANSLAR.md
 M docs/MCP.md
 M docs/PROJE_BICIMI.md
 M docs/VFXCLI.md
 M tools/EditorUiSandbox/Program.cs
 M tools/EffectsSandbox/Program.cs
 M tools/EngineSandbox/Program.cs
 M tools/McpSandbox/Program.cs
 M tools/RenderSandbox/Program.cs
 M tools/vfxcli/Program.cs
 M tools/vfxmcp/VfxTools.cs
?? MyProject.Effects/BuiltIn/Generators/
?? MyProject.Effects/BuiltIn/Transitions/sc_*.sksl   (G52)
?? MyProject.Effects/BuiltIn/sc_*.sksl               (G52)
?? MyProject.Effects/BuiltInGenerators.cs
?? MyProject.Engine/Commands/CommandRegistry.Generator.cs
?? MyProject.Engine/Commands/GeneratorCommands.cs
?? MyProject.Engine/Model/GeneratorLibrary.cs
?? MyProject.Engine/Render/GeneratorInstanceFactory.cs
?? MyProject.UI/Editor/Timeline/TimelineView.Generator.cs
?? _PLANLAMA/GOREVLER/G52_shaderscom_tasima.md
?? _PLANLAMA/GOREVLER/G59_uretici_katman.md
?? _PLANLAMA/GOREVLER/_DALGA_D7_ORTAK.txt
?? tools/EditorUiSandbox/G59Tests.cs
?? tools/EffectsSandbox/Program.G59.cs
?? tools/EngineSandbox/Program.G59.cs
?? tools/McpSandbox/Program.G59.cs
?? tools/RenderSandbox/Program.G59.cs
?? tools/RenderSandbox/golden/g59_flare_over_video.png
?? tools/RenderSandbox/golden/g59_motion.png
```

### Sorunlar
**check.ps1 (26.11.2026, ekran kilitli, o anki G52 ağacıyla):** GEÇTİ: Library, Mcp, PackUi, PresetUi, Security, ShaderUi, ThemeUi, Timeline, Video. KALDI:

| Sandbox | Kalan | Neden |
|---|---|---|
| EffectsSandbox | 3 | G52'nin `sc_*` efektleri: "16 yerleşik efekt", "Dokunulmayan 59…", "G58 geri uyum: 76 eski … [sorunlu: 15]" |
| EngineSandbox | 1 (1404 geçti) | "g53 katalog: 14 geçiş" (G52 ile 25) |
| ExportUiSandbox | 2 | "14 geçiş" (25) |
| RenderSandbox | 3 (760 geçti) | "g53: 14 yerleşik geçiş" + **`parite sc_dagitma` en büyük kanal farkı 15 > 2/255** ve onun özet satırı (79/82) — G52 bakmalı |
| EditorUiSandbox | 13, koşu G60'ta kesildi | Kilitli ekran: G64 (12) + G60 menü (istisna). Sonraki gruplar (G53, G47, G63, G59) bu koşuda hiç çalışmadı |

**EditorUiSandbox tek tek (özel masaüstü):** G60 (28), G64 (86), G63 (35), G47 (50), G59 (38) tümü GEÇTİ; G53'te yalnız 3 "14 geçiş" kontrolü kaldı (27 geçti). Bunun için deponun geçici bir KOPYASINDA `ScreenCapture`'ın ekran okuma hatası yutuldu ve çocuk süreçte ilgili grup çağrıldı; depodaki dosyalar değişmedi. Yani G64/G60 kalmaları kod değil kilit kaynaklı. G60'tan sonraki tam sıra tek süreçte bir arada koşulmadı: BM kilitsiz `check.ps1` koşsun.

**Test sırasında bulunup düzeltilenler:** altıncı araç düğmesi 1280'de G43-c kuralını bozuyordu; `setGenerator` her seferinde uzun "varsayılana döndü" listesi yazıyordu; `meshgrad` renkleri soluktu.

### Kendi kararım:
- Üretici klipte `IsImage` true kalır (süresi `durationMs`), ayrıca `IsGenerator`. Üretici zarfı belgeye yazılmaz, klip süresinden türetilir; öğede `startMs`/`envelope`/`blend` değiştirilemez.
- `image` okumak uyarı değil HATA; tek geçişli üreticiye motor `uniform shader image;` satırını kendisi ekler (zincir bunu zorunlu tutuyor).
- Üretici kodları efekt listesine karışmaz (`GeneratorLibrary`/sarmalayıcı); `addEffect gradient` reddedilir, `addGenerator` önerilir. Üretici öğesi tek başına silinmez/taşınmaz (klip kimliği önerilir).
- Ayrı "tohum" parametresi yok: öğe tohumu (`uSeed`) kullanılır, `addGenerator` `seed` kabul eder. Kare önbelleği eklenmedi (belirlenimlilik riski, hız kapı içinde).
- `setGenerator`: seçimde seçenek ADI eşleşirse korunur; uyarıda yalnız kullanıcının değiştirdiği (varsayılandan farklı / keyframe'li / modülatörlü) ayarlar sayılır; karışım yalnız eski varsayılandaysa yenisine geçer.
- shaders.com'dan kod alınmadı, bu yüzden dosyalarda kaynak/lisans alanı yok.
- Sahiplik dışı tek satır: `CommandRegistry.cs`'ye `AddGeneratorCommands();` (komutların kaydı için zorunlu).
- Bu arada düzeltildi: `vfxcli catalog --transitions` hiç çalışmıyordu (bayrak `a.Has` ile aranıyordu). `describe-effect` yoktu, eklendi. MCP'de yeni araç yerine `list_effects` seçeneği.
- Altıncı araç düğmesi 1280'de eski beş metni gizliyordu: yer yetmeyince düğme arası boşluk 0 ve ◀◆ ◆▶ 28 px (geniş pencerede eski yerleşim aynı).
- `meshgrad` varsayılan yumuşaklığı 0,28 (0,5'te renkler gri-yeşile karışıyordu).
- Videosuz projede önizleme, PNG kaydet ve kütüphaneden yerleştirme açıldı (`EditorForm`).

### BM'den istek:
1. `TimelineView.Actions.cs` `AddClipCopy` ve `Clipboard.cs` `AppendClipPaste`: üretici klipte `addClip` medyasız gidiyor → Ctrl+D / yapıştır hata veriyor (anlaşılır mesajla). Öneri: `c.Generator != null` ise `addGenerator {generator, params, seed, blend, track, startMs, durationMs}`, sonra aynı dönüşüm/maske/keyframe/efekt komutları.
2. `GizmoGeometry.ClipFrame` medyasız klip için null → önizlemede üretici klip sürüklenip ölçeklenemiyor (tuval boyutlu kutu kullanılmalı); üretici tutamakları klip dönüşümünü/kilidi/gizliyi hesaba katmıyor.
3. `ItemInspector`: üretici öğesinde anlamsız "Başlangıç", "Karışım modu" ve Zarf kartı görünüyor (komut reddediyor/yok sayıyor); gizlenmeli.
4. `ExportDialog` medya istiyor → videosuz üretici projesi arayüzden dışa aktarılamıyor (düğme gri; `vfxcli render` çalışıyor). Demo için önemli.
5. Videosuz projede `EffectListView` "Önce bir video açın" diyor; kütüphane kullanıcı üreticilerini efekt gibi listeliyor; tam ekran medya istiyor.
6. Bölünen / başı kırpılan üreticide zaman 0'dan başlıyor (süreklilik için klipte kayma alanı gerekir).
7. `PreviewPlayer.LeaveComposition` → `DoOpen` oynatma kafasını kare 0'a atıyor (eski davranış; son üst katman geri alınınca görülüyor).
8. G52 yeni geçiş ekleyince eski G53 "14 geçiş / 14 kart" testleri KALDI oluyor (sahibi G52/BM).

### Ne öğrendik?
Efekt hazır bir resmi alıp değiştirir; **üretici** hiç resim almadan her pikselin rengini yalnız konumundan, zamandan ve ayarlardan hesaplar, bu yüzden video olmadan da çalışır. **Gradyanda** her piksel için 0 ile 1 arası bir "yol" sayısı bulunur (ok yönünde ne kadar ilerde ya da merkeze ne kadar uzak) ve `mix(renkA, renkB, t)` ile boyanır: 0'da tam A, 1'de tam B, ortada yarı yarıya. **Değer gürültüsü**, bir ızgaranın köşelerine tohumdan gelen rastgele sayılar koyup aralarını yumuşakça doldurmaktır. **Oktav**, aynı gürültüyü her seferinde iki kat sık ve yarı güçte üst üste eklemektir: büyük bulut lekelerinin üstüne ince ayrıntı biner. **Lens parlaması** siyah zemine yalnız ışık çizer; **Ekran** karışımı `1 − (1−a)(1−b)` olduğu için siyah alttaki videoyu hiç değiştirmez, parlak yerler ise gerçek ışık gibi yalnız aydınlatır.

### G59-b (düzeltme turu, 26.11.2026)

| Madde | Durum | Ne yapıldı · hangi test (bilerek-boz dahil) |
|---|---|---|
| 1. Ctrl+D / yapıştır | ✅ | Yalnız `c.Generator != null` dalı: `addGenerator` + öğe güç/karışım/etiket, dönüşüm, maske, keyframe, modülatör, klip efektleri; tek Batch. G52'nin `CarryUntilEnd` satırları yerinde. UI: kopya = özgün, tek adım, Ctrl+Z bayt aynı, efekt+üretici birlikte; bilerek-boz: ayar değişince "farklı" |
| 2. Tuval tutamakları | ✅ | `ClipFrame` üreticide tuval boyutlu kutu; üretici öğesi tutamakları klip kutusunda, kilit/gizli sayılıyor. EngineSandbox 9 kontrol; UI gerçek fare: gövde, köşe, ışık kaynağı sürükleme; bilerek-boz: kilitli izde oynamaz, zaman dışında yok |
| 3. Denetçi | ✅ | Üretici öğesinde Başlangıç, Karışım modu, Zarf gizli ("Varsayılanlara dön" zarf göndermiyor; "preset kaydet" de gizli). bilerek-boz: sıradan efektte görünür |
| 4. Videosuz dışa aktarma | ✅ | Düğme etkin; süre proje sonundan, boyut tuvalden, ses yoksa sessiz. UI gerçek tık → pencerede "Başlat" → `g59b_cikti.mp4`; ffprobe 854x480, **36 kare** (1,5 sn × 24), ses akışı yok. bilerek-boz: bomboş projede düğme kapalı |
| 5. Liste / kütüphane / tam ekran | ✅ | Videosuz projede listeden efekt eklenir; kullanıcı üreticisi efekt seçicisinde ve kütüphane kartlarında yok ("Üretici ▾"da var); tam ekran açılır. bilerek-boz: bomboş projede "Önce bir video açın" ve tam ekran açılmaz; kullanıcı efektinin kartı durur |
| 6, 7 | — | BM backlog'a aldı |

**Ayrıca bulunan ve düzeltilen (benim G59 hatam):** videosuz projede oynatma çubuğu belgenin kare hızını almıyordu (`SyncPlayerMedia` yol null → null diye erken dönüyordu); 24 fps projede süre yanlış görünürdü.

**Değişen dosyalar (bu tur):** `MyProject.UI\Editor\Timeline\TimelineView.Actions.cs`, `.Clipboard.cs`, `.Generator.cs`; `MyProject.Engine\Gizmo\GizmoGeometry.cs`; `MyProject.UI\Editor\ItemInspector.cs`, `EditorForm.cs`, `EffectListView.cs`, `Library\LibraryPanel.cs`; `MyProject.UI\Export\ExportDialog.cs`; testler: yeni `tools\EditorUiSandbox\G59bTests.cs`, `G59Tests.cs`, `tools\EngineSandbox\Program.G59.cs`.

**Testler (check.ps1 KOŞULMADI, istenen gibi):** EngineSandbox 1442 GEÇTİ · ExportUiSandbox 116 GEÇTİ · EditorUiSandbox G59 grubu (G59 + G59-b) 76 GEÇTİ.
Eski testlere etkisini görmek için **tüm EditorUiSandbox** (25 grubun hepsi) deponun geçici bir kopyasında, özel masaüstünde ve ayrı geçici klasörde koşuldu: **1370 GEÇTİ, 3 KALDI**; kopyada yalnız test koşumu değiştirildi (ekran okuma hatası yutuldu), depo dosyaları değişmedi. Kalanlar:
- G35 "SendInput gerçek fare tıkı": özel masaüstünde SendInput çalışmaz (ortam).
- Project grubu ekran okuma istisnasıyla kesildi → okuma yutularak tek başına yeniden koşuldu: 63 GEÇTİ, 1 KALDI "Kaydet ≤ 100 ms (113 ms)".
- G64 "UI duraklaması 426 ms < 50" → tek başına yeniden koşuldu: o kontrol geçti, bu kez "shake ucuz < 30 ms (101 ms)" kaldı (85 GEÇTİ). Üçü de süre ölçümü; o sırada başka bir EditorUiSandbox koşuyordu (yük). İşlevsel KALDI yok.
**BM kilitsiz ve boş makinede koşsun:** tık testleri özel bir Windows masaüstünde koştu; görüntü `%TEMP%\EditorUiSandbox\screen_g59_b_inspector_dark.png`. G59 testi artık gerçek masaüstünü yalnız makine ≥ 60 sn boştaysa kullanıyor (kullanıcı başındayken araya giren pencereler 11 sahte KALDI üretmişti).

**Kendi kararım:** efekt seçicisi/kütüphane süzmesi dışında Kütüphanem (veritabanı) yöneticisine dokunmadım; kullanıcı üreticisinin kodu oradan düzenlenir (editör kütüphanesindeki kartı artık yok). Videosuz "dışa aktar" düğmesi, editörde önizlenecek bir şey varken (üretici klibi) etkin; pencere ise çizilebilir her videosuz belgeyi kabul ediyor.

**Not:** G52'nin `check.ps1` koşusunun son dakikalarında (18:43) benim tam arayüz koşum kısa süre çakıştı; kapattım. O koşunun `VideoSandbox` adımında hız kaynaklı KALDI varsa tek başına yeniden koşulmalı.

---

## BAŞMÜHENDİS İNCELEMESİ
Sonuç: ✅ **onay** (G59 + G59-b), 26.11.2026.
- PNG: 8 üretici temas sayfası temiz (gradyan/akan/desen/gürültü/plazma/kutup ışığı/lens/düz). Denetçide "Üretici" kartı + "Üretici ayarları →" yolu, videosuz projede "← Klip ayarlarına dön" doğru.
- G59-b 1–5 ✅: Ctrl+D/yapıştır üretici klip (G52 `CarryUntilEnd` satırları korundu), tuval tutamakları, denetçide anlamsız alanlar gizli, videosuz dışa aktarma (ffprobe 36 kare), videosuz efekt listesi.
- BM strict (26.11 19:05, tam check.ps1): Engine/Render/Mcp/ExportUi/Video… GEÇTİ. Kilitsiz yeniden koşu (21:42): **EditorUiSandbox 1389/1389 GEÇTİ (gerçek fare, G59 + G59-b grupları dahil)**.
- ⚠️ kabul: 1280 genişlikte yalnız ✦ simgesi (geniş pencerede yazılı "Üretici ▾").
- İzlenecek: EffectsSandbox bir kez (G52'nin kilitli koşusunda) G59 bölümünde 0xC0000374 yığın bozulmasıyla çöktü; BM'nin iki strict koşusunda ve tek başına koşularda tekrarlamadı.
- Backlog: (6) bölünen/başı kırpılan üreticide zaman sürekliliği (klipte kayma alanı), (7) LeaveComposition → oynatma kafası kare 0; shaders.com Textures'tan kalan ~40 üretici (G52-b).
