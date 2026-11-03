# G37 · ProjectDocument v2 (şema 2): medya havuzu, klipler, tuval, ses/yazı izi, grup, maske, kamera, Animatable — render YOK

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga A (G37 ‖ G38 ‖ G39), K-033 |
| Bağımlılık | commit 6b93827 |
| Boyut | büyük |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Ortak kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu dosyanın en altındaki "WORKER RAPORU"nu yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi baştan sona oku (kod kuralları, katmanlar, tuzaklar, test düzeni). Bu promptla çelişirse bu prompt geçerlidir.
- AYNI ANDA 2 worker daha aynı klasörde çalışıyor (Dalga A: G37 ProjectDocument v2, G38 arayüz kiti, G39 ffmpeg hata denetimi + bilerek-boz).
  Dosya sahipliği aşağıdaki tabloda. Başkasının dosyasına DOKUNMA. "Ortak" dosyalarda yalnız EKLE (başkasının satırını değiştirme/silme) ve her
  düzenlemeden HEMEN ÖNCE dosyayı yeniden oku.
- Derleme başka worker'ın yarım değişikliği yüzünden kırılırsa (hata senin dosyanda değilse): 2–3 dk bekle, yeniden dene; onu düzeltmeye kalkma, raporda yaz.
  Kendi projeni ayrı derleyebilirsin: `dotnet build <proje.csproj>`.
- check.ps1'i yalnız işin sonunda çalıştır. Paralel koşular ortak %TEMP% klasörleri ve aynı anda ffmpeg yüzünden sahte KALDI verebilir: KALDI görürsen
  ilgili sandbox'ı tek başına yeniden çalıştır (`dotnet run --project tools\<Ad>Sandbox --no-build`) ve raporda belirt. Hız uyarıları (strict değil) kapı değildir.
- MyProject.UI.exe açıksa KAPATMA (öğrencinin olabilir); derleme kilitlenirse `-p:OutDir=<scratch>` ile derle ve raporda yaz.
- git commit ATMA. git stash / checkout / reset / clean / restore YAPMA (başkalarının yarım işi silinir). Ağaçta commit dışı `MyProject.Effects\Glsl\` ve
  `tools\ShaderUiSandbox\GlslSamples.cs` var (rafta bir görev): dokunma, silme.
- **Bilerek-boz kuralı (yeni, hepsine):** yazdığın her yeni kontrol grubunda en az bir "bilerek-boz" kontrolü olsun: bilinen KÖTÜ girdi kontrolden
  DÜŞMELİ (ör. bozuk dosya → hata bekleniyor), bilinen İYİ girdi GEÇMELİ. Böylece kontrolün gerçekten bir şey yakaladığı kanıtlanır.
  Çıktıda adı "bilerek-boz:" ile başlasın.

## Dosya sahipliği (Dalga A)
| Görev | Yalnız o yazar |
|---|---|
| G37 ProjectDocument v2 | MyProject.Engine\ kökündeki dosyalar (ProjectDocument*.cs, ProjectMigrations.cs, ProjectFile.cs, ProjectDescriber.cs, EditorSession.cs, Suggest.cs, TimeMap.cs, yeni Animatable/Timeline dosyaları — yeni dosyalar için `MyProject.Engine\Model\` klasörü kullanılabilir), MyProject.Engine\Commands\, tools\EngineSandbox, docs\PROJE_BICIMI.md (yeni) |
| G38 Arayüz kiti | MyProject.UI\Controls\ (yeni dosyalar + mevcut kit dosyaları), MyProject.UI\Editor\ItemInspector.cs, MyProject.UI\Editor\TransportBar.cs, MyProject.UI\Editor\EditorForm.cs (yalnız bağlantı), MyProject.UI\Editor\FullscreenPreviewForm.cs, MyProject.UI\Presets\ParamPanel.cs, tools\EditorUiSandbox, tools\PresetUiSandbox, docs\TASARIM.md (yalnız yeni kontrollerin bölümü) |
| G39 ffmpeg hata denetimi + bilerek-boz | MyProject.Video\ (AudioOutput.cs hariç), MyProject.Engine\Render\, MyProject.Engine\Preview\PreviewAudio.cs, tools\vfxcli\, tools\VideoSandbox, tools\RenderSandbox, tools\EffectsSandbox, tools\LibrarySandbox, tools\TimelineSandbox, tools\ExportUiSandbox |
| **Ortak (yalnız ekle, hemen önce yeniden oku)** | MyProject.Engine\EngineError.cs (yeni hata kodu sabitleri), MyProject.UI\UiTheme.cs (yeni belirteç), tools\McpSandbox\Program.cs (yalnız komut sayısı gibi sabitlerin güncellenmesi gerekirse) |
- Burada adı geçmeyen dosyaya (README.md, CLAUDE.md, check.ps1, Database\, BLL/DAL, MyProject.Effects\, hocanın/öğrencinin giriş formları, PreviewPlayer.cs …) DOKUNMA;
  gerekirse raporda "BM'den istek" olarak yaz.

## Görev
Bugünkü ProjectDocument v1 dar: tek medya, tek "effects" izi, sabit sayı parametreler. Editör gerçek bir video editörüne dönüşecek (kes/kırp, ikinci video,
ses izi, yazı, keyframe, maske, kamera, kombo grubu). Önce MODEL: belgeyi şema 2'ye çıkar, v1 dosyaları otomatik yükselt, yeni alanları düzenleyen komutları
ekle, zamana göre değer hesaplayan saf fonksiyonları yaz. **Render bu görevde DEĞİŞMEZ** (sonraki görev "Compositor" yapacak): bugünkü Renderer/RenderService
ana videoyu ve effects izini aynen çizmeye devam etmeli; bütün altın kareler aynı kalmalı.

## Okunacak dosyalar (önce bunlar; gereksiz geniş arama yapma)
- MyProject.Engine\ProjectDocument.cs, ProjectDocument.Json.cs, ProjectMigrations.cs, ProjectFile.cs, ProjectDescriber.cs, EditorSession.cs, TimeMap.cs, EngineError.cs
- MyProject.Engine\Commands\ (CommandRegistry, CommandInfo, ArgsValidator, EffectCommands, CommandContext)
- MyProject.Effects\EnvelopeSpec.cs (zarf eğrileri: aynı eğri fonksiyonlarını keyframe yumuşatmasında YENİDEN KULLAN, kopyalama)
- tools\EngineSandbox\ (kalıp), docs\VFXCLI.md ve docs\MCP.md (komutların dışarıdan nasıl göründüğü)
- Doc.Media / EffectsTrack / Track.Items kullanan yerleri bul (`grep -rn "\.Media\b\|EffectsTrack\|\.Items\b" --include=*.cs`) — uyumluluk için.

## Ayrıntılar

### 1) JSON biçimi (şema 2) — kanonik örnek
{ "schemaVersion": 2, "fps": "30/1",
  "canvas": { "width": 1080, "height": 1920, "background": "#000000" },
  "media": [ { "id": "md_1", "kind": "video", "path": "...kopya.mp4", "sourcePath": "...orijinal.mp4", "durationMs": 16946, "width": 478, "height": 850, "hasAudio": true },
             { "id": "md_2", "kind": "audio", "path": "...muzik.m4a", "durationMs": 30000 },
             { "id": "md_3", "kind": "image", "path": "...sticker.png", "width": 512, "height": 512 } ],
  "camera": { "x": 0.5, "y": 0.5, "zoom": 1, "rotationDeg": 0, "shake": { "amp": 0, "freq": 8, "seed": 1 } },
  "tracks": [
    { "id": "trk_v1", "kind": "video", "items": [
        { "id": "cl_1", "media": "md_1", "startMs": 0, "inMs": 1200, "outMs": 6400, "speed": 1,
          "transform": { "x": 0.5, "y": 0.5, "scale": 1, "rotationDeg": 0, "flipH": false, "flipV": false, "opacity": 1, "crop": { "l": 0, "t": 0, "r": 0, "b": 0 } },
          "volume": 1, "fadeInMs": 0, "fadeOutMs": 0, "effects": [ ], "mask": null } ] },
    { "id": "trk_1", "kind": "effects", "items": [ /* bugünkü EffectItem biçimi aynen; + isteğe bağlı "mask", "group" */ ] },
    { "id": "trk_a1", "kind": "audio", "items": [ { "id": "cl_2", "media": "md_2", "startMs": 0, "inMs": 0, "outMs": 30000, "speed": 1, "volume": 0.6, "fadeInMs": 0, "fadeOutMs": 500 } ] },
    { "id": "trk_t1", "kind": "text", "items": [ { "id": "tx_1", "text": "Merhaba", "startMs": 0, "durationMs": 2000,
        "transform": { "x": 0.5, "y": 0.85, "scale": 1, "rotationDeg": 0, "opacity": 1 }, "style": { } } ] } ],
  "groups": [ { "id": "gr_1", "label": "Vuruş kombosu", "items": [ "fx_3", "fx_4", "fx_5" ], "sourcePackId": 7 } ],
  "markers": [ ], "idCounters": { "fx": 5, "mk": 0, "md": 3, "cl": 2, "tx": 1, "gr": 1, "trk": 4 } }

Kurallar (eski kurallar sürer: kalıcı metin kimliği ASLA yeniden verilmez, dış biçimde tamsayı ms + alan adında birim, konum/boyut 0–1, efekte `code` ile başvuru):
- **Iz sırası:** `tracks` listesi ALTTAN ÜSTE çizim sırasıdır. Bir effects izi, listede kendinden ÖNCE gelen her şeye uygulanır (ayar katmanı). Ses izleri görüntüye girmez.
- **Klip:** kaynağın [inMs, outMs) aralığı; zaman çizgisinde `startMs`'ten başlar. Video/ses/görüntü (image) klibi aynı sınıf (`ClipItem`); image klibinde in/out yok,
  `durationMs` var. Aynı izde klipler ÜST ÜSTE BİNMEZ (komutlar reddeder; hata + "en yakın boş yer: … ms" ipucu).
- **Klip efektleri:** `effects` = yalnız o klibe uygulanan EffectItem listesi (aynı biçim, aynı "fx" kimlik sayacı).
- **Maske:** `{ "shape": "rect|ellipse", "x", "y", "w", "h", "feather", "invert" }` (0–1; feather 0–0,5). Efekt öğesinde ve klipte olabilir. ("path"/"fourier" sonra; şimdi bilinmeyen şekil → anlaşılır hata + geçerli değerler.)
- **Kamera:** tüm tuvale uygulanan dönüşüm; alanlar yukarıda. Hepsi Animatable.
- **Grup:** kombo bırakıldığında öğeleri birlikte tutar; grup yalnız kimlik listesidir (öğeler yerinde durur). Bir öğe en fazla bir grupta.
- **Yazı öğesi:** `text` düz metin; `style` serbest JObject (sonraki görev dolduracak; şimdi olduğu gibi saklanır, doğrulanmaz). `{…}` yer tutucuları da olduğu gibi saklanır.
- **Synth/ses üretimi** için şimdi alan EKLEME (sonraki dalga).

### 2) Animatable (keyframe) — sayı olan her alan iki biçimden biri olabilir
`12`  ya da  `{ "keys": [ { "tMs": 0, "v": 0, "ease": "smooth" }, { "tMs": 500, "v": 40 } ] }`
- `tMs` öğenin KENDİ başlangıcına göre (klip/efekt/yazı için `startMs`'ten itibaren; kamera için proje başından). Anahtarlar `tMs`'e göre sıralı tutulur, aynı tMs iki kez olmaz.
- `ease` = o anahtardan SONRAKİ parçanın eğrisi: `linear | smooth | exp | step | bounce` (zarf eğrileriyle aynı adlar; EnvelopeSpec'teki fonksiyonları kullan;
  orada olmayan varsa küçük, yorumlu bir fonksiyon ekle ve "gözle ne yapar"ını yaz). Varsayılan `linear`. İlk anahtardan önce ilk değer, sondan sonra son değer.
- Animatable olan alanlar: `params.*` (sayı olanlar; renk değil), `intensity`, `mix`, `transform.x/y/scale/rotationDeg/opacity`, `crop.*`, `volume`, `mask.x/y/w/h/feather`,
  `camera.x/y/zoom/rotationDeg`, `camera.shake.amp/freq`, klip `speed`.
- **C# tasarımı (uyumluluk için ZORUNLU):** mevcut `double`/`JObject` özellikler TİP DEĞİŞTİRMEZ (Renderer, ItemInspector, ArgsValidator bunları okuyor).
  Taban değer bugünkü özellikte kalır; anahtarlar ayrı tutulur: her öğede `Dictionary<string, List<Keyframe>> Animations` (anahtar = yol: "intensity",
  "params.amplitude", "transform.x" …). JSON'a yazarken o yolda anahtar varsa sayı yerine `{"keys":[…]}` yazılır; okurken tersine. Taban değer = ilk anahtarın değeri.
- Değerlendirici: `Animatable.Evaluate(double baseValue, List<Keyframe> keys, long localMs)` + kolaylık `ValueAt(item, "params.amplitude", localMs)`. Saf, belirlenimli.
- **Zarf (uEnv) kalır:** zarf genel güç eğrisidir, keyframe tek parametrenin eğrisi; ikisi ÇARPILIR (bunu render yapacak; sen docs'a yaz).
- **Hız (`speed`) keyframe'li olabilir:** kaynak zamanı = inMs + ∫₀^(t−startMs) speed(τ) dτ. Doğrusal/step parçalarda kesin (yamuk/dikdörtgen alan),
  diğer eğrilerde sabit 1 ms adımlı sayısal toplam (belirlenimli). Hız aralığı 0,1–10 (geri sarma yok). Klibin zaman çizgisi süresi: kaynak outMs'e ulaştığı an
  (sabit hızda (out−in)/speed). Bunu yorumla: "hız eğrisinin altındaki alan = kaynakta kat edilen süre".

### 3) Timeline sorguları (saf fonksiyonlar, render bunları kullanacak)
- `Timeline.ActiveAt(doc, ms)` → o anda etkin klipler (iz sırasıyla), etkin efekt öğeleri, yazılar.
- `Timeline.SourceMs(clip, ms)` → klibin kaynak zamanı (hız dahil); `Timeline.ClipEndMs(clip)`; `Timeline.ProjectDurationMs(doc)` (en geç biten öğe).
- K-024 kuralı: kare ↔ ms çevirisi yalnız TimeMap ile.

### 4) Yükseltme v1 → v2 (ProjectMigrations.Steps[1])
- `media` (tek nesne) → `media: [ { id: "md_1", kind: "video", … } ]`; yeni `trk_v1` (kind video) izi LİSTENİN BAŞINA, içinde `cl_1` = { media md_1, startMs 0, inMs 0,
  outMs = durationMs, speed 1, varsayılan transform }; mevcut effects izi(leri) aynen ardından. `canvas` = medya boyutu (yoksa 1920x1080), arka plan #000000.
  `camera` varsayılan. idCounters'a yeni önekler. hasAudio bilinmiyorsa alanı yazma (null = bilinmiyor).
- Medyasız v1 belge (henüz video açılmamış) → boş `media`, video izi yok, canvas 1920x1080.
- `CurrentSchemaVersion = 2`. v2 dosyası v1 okuyucuya değil, bizim okuyucumuza: v3 gelirse aynı mekanizma.
- Uyumluluk özellikleri (mevcut kod derlensin, davranış aynı kalsın): `doc.Media` → ilk video medyası (yoksa null); setter → md_1'i değiştirir/ekler ve
  ana klip (ilk video izinin ilk klibi) yoksa tüm süreyi kaplayan klip oluşturur, varsa outMs'i yeni süreye kırpar. `EffectsTrack` aynı (ilk effects izi).
  `Track.Items` effects izinde `List<EffectItem>` olarak KALIR; video/ses izleri için `Track.Clips` (List<ClipItem>), yazı için `Track.Texts` (List<TextItem>) —
  JSON'da hepsi "items". Bu ayrımı belgede yorumla.

### 5) Yeni komutlar (CommandRegistry'ye; kendini tanıtan ad + açıklama + argüman şeması; hata `{code, message, hint}` + "bunu mu demek istediniz")
`addMedia {path, kind?}` (ffprobe bilgisini çağıran verir ya da MediaImporter yolu — Engine'de ffprobe'u nasıl çağırdığına bak; çalışma kopyası üretimi BUGÜNKÜ akışta kalır),
`addClip {track?, media, startMs, inMs?, outMs?}` (track yoksa uygun türde yeni iz oluşturur), `moveClip {id, startMs, track?}`, `trimClip {id, inMs?, outMs?}`,
`splitAt {id, atMs}` (iki klip: sol eski kimlik, sağ yeni kimlik; klip efektleri ve keyframe'ler zamana göre bölünür/kopyalanır — kuralı docs'a yaz),
`removeItem` (var olanı klip/yazı/grup için genişlet), `setClip {id, speed?, volume?, fadeInMs?, fadeOutMs?}`, `setTransform {id, x?, y?, scale?, rotationDeg?, flipH?, flipV?, opacity?, crop?}`,
`setCanvas {width, height, background?}` (hazır: "9:16" | "16:9" | "1:1" | "4:5" kısaltmaları da kabul; 1080 tabanlı; çift sayı),
`setCamera {x?, y?, zoom?, rotationDeg?, shake?}`, `setMask {id, mask|null}`, `setKeyframe {id, path, tMs, v, ease?}` (path örn. "params.amplitude"; geçersiz yol → geçerli yolların listesi),
`removeKeyframe {id, path, tMs}`, `clearKeyframes {id, path}`, `addText {track?, text, startMs, durationMs, transform?, style?}`, `setText {id, text?, startMs?, durationMs?, style?}`,
`groupItems {ids, label?}`, `ungroup {id}`, `addTrack {kind}`, `moveTrack {id, index}`.
- Hepsi geri al/yinele (belge görüntüsü) ile çalışır; `Batch` içinde atomik. Mevcut komutlar (addEffect, placePack, setItem, setParam …) davranış değiştirmez;
  `placePack` artık yerleştirdiği öğeleri bir GRUP olarak da kaydeder (sourcePackId ile).
- `DescribeProject` (ProjectDescriber) v2'yi anlatır: tuval, medya, izler sırasıyla, klipler (kaynak aralığı, hız), keyframe'li alanlar, gruplar. LLM'in okuyacağı metin: kısa, düzenli.

### 6) Belge: docs\PROJE_BICIMI.md (yeni) — şema 2'nin TEK tanımı
Alanlar, birimler, iz sırası kuralı, Animatable biçimi + eğriler (her birinin gözle ne yaptığı: smooth = yumuşak kalkış/iniş, exp = hızlı başlayıp yavaşlar…),
hız integrali, v1→v2 yükseltmesi, komut listesi ve birer JSON örneği. EFEKT_YAZMA.md gibi: insan ve LLM için.

## Testler (tools\EngineSandbox; mevcut kontroller GEÇMEYE devam etmeli)
- v1 → v2: mevcut örnek v1 projeleri (sandbox'ın kendi örnekleri + tools\demo varsa) açılıyor; yükseltilmiş belge yeniden kaydedilip açılınca bayt bayt aynı JSON.
- Animatable: linear/step tam değerler; smooth orta noktada 0,5; ilk anahtardan önce/sondan sonra sabit; aynı tMs iki kez → hata.
- Hız integrali: speed 2 sabit → 1000 ms'de kaynak +2000; speed keys 1→3 doğrusal 1000 ms'de → alan 2000 ms (±0); clip süresi çözümü.
- Komutlar: split → iki klip, toplam süre korunur, kimlikler yeni; üst üste binen moveClip reddedilir (ipucunda en yakın boş yer); setCanvas "9:16" → 1080x1920;
  setKeyframe geçersiz yol → hata + öneri; group/ungroup; geri al hepsini eski hâline getirir.
- Belirlenimlilik: aynı komut dizisi → bayt bayt aynı JSON.
- **bilerek-boz:** bozuk v2 belgeleri (eksik media kimliği, binen klipler, keys sırası bozuk, bilinmeyen maske şekli, speed 0) → her biri anlaşılır hata vermeli.
- Uyumluluk: RenderSandbox/EditorUiSandbox/TimelineSandbox/McpSandbox'ı (dokunmadan) çalıştır: v1 davranışı aynı mı. McpSandbox yalnız komut sayısı yüzünden
  kalırsa o sabiti güncelle (ortak dosya kuralı).

## Bitti sayılır
- [ ] dotnet build MyProject.sln → 0 hata
- [ ] Şema 2 okuma/yazma + v1→v2 yükseltme; eski projeler açılıyor, render çıktısı DEĞİŞMEDİ (RenderSandbox + EffectsSandbox altın kareleri geçiyor)
- [ ] Animatable + değerlendirici + hız integrali, testli
- [ ] Yeni komutların hepsi kayıtta, geri al/yinele ve Batch ile çalışıyor, vfxcli `commands` listesinde görünüyor
- [ ] docs\PROJE_BICIMI.md yazıldı
- [ ] EngineSandbox'ta bilerek-boz kontrolleri
- [ ] check.ps1 çıkış 0 (paralel koşu sahte KALDI verebilir: tek başına yeniden koş)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, uyumluluk için dokunduğun ya da
dokunman gereken sahiplik dışı yerler (BM'den istek), tahminler; öğrenciye 3–6 cümle "Ne öğrendik?" (keyframe arası yumuşatma, hız eğrisinin altındaki alan neden kaynak süresidir).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Uyumluluk: Media setter + Items/Clips ayrımı mevcut UI'yı kırdı mı? EditorForm/TimelineView derleniyor ve davranış aynı mı (G38 aynı anda EditorForm'da).
- Altın kareler değişmemeli (render dokunulmadı mı?).
- splitAt'ta keyframe ve klip efektlerinin bölünme kuralı mantıklı mı, docs'ta mı.
- Animations sözlüğünün JSON gidiş-dönüşü bayt bayt aynı mı (sıralama!).

---

## WORKER RAPORU
**Durum (2026-11-03, devam oturumu): ✅ bitti. `check.ps1` çıkış 0 → "TUM KONTROLLER GECTI (13 sandbox)".** Commit atılmadı.

**Bu oturumda yapılan (önceki worker'ın ağaçtaki işinin üstüne):**
- `tools\EngineSandbox\Program.Schema2.cs` (yeni, partial): T21 v1→v2 yükseltme, T22 Animatable, T23 hız integrali, T24 klip komutları, T25 keyframe/yazı/grup/kamera/maske/iz/Batch, T26 belirlenimlilik, T27 ActiveAt/ProjectDuration/Describe, T28 bilerek-boz (19 bozuk v2 belgesi + sağlam kontrol). EngineSandbox: 279 kontrol GEÇTİ.
- `tools\EngineSandbox\Program.cs`: T12/T16 beklenen DescribeProject metinleri v2 betimlemesine (tuval, izler, gruplar) uyarlandı.
- `docs\PROJE_BICIMI.md` yazıldı (alanlar, iz sırası, Animatable + eğriler, zarfla çarpım, hız integrali, v1→v2, komutlar + örnek, splitAt kuralı).
- Sahiplik dışı düzeltmeler (BM izniyle, yalnız ilgili satırlar): `tools\RenderSandbox\Program.cs` (T08 effects izini `kind` ile bulur, beklenen yol gerçek iz indeksi; `media[0].sourcePath`; `commands` sayısı 9 → 28), `tools\ExportUiSandbox\Program.cs` (T08 effects izi `kind` ile), `tools\McpSandbox\Program.cs:107` (`media[0].sourcePath`), `tools\vfxmcp\VfxTools.cs` ProjectJson (yalnız effects izlerinin öğeleri döner; `media` artık dizi).
- Tuzak (testte yaşandı): `EditorSession` her komutta belgeyi değiştirdiği için `var d = s.Document;` önbelleği bayatlar; hep `s.Document` oku.

**Bulgular / BM'ye notlar:**
- Tuval genişliği/yüksekliği yüklemede çift sayı zorlanmaz (ffprobe tek boyut verebilir, eski v1 açılmasın diye); çift sayı kuralı yalnız `setCanvas` komutunda. Kimlik sayacı geride kalmış elle düzenlenmiş dosya hata değil, açılışta yükseltilir (T13 ile uyumlu).
- İlk `check.ps1` koşusunda RenderSandbox yalnız `commands` sayısı (9) yüzünden kalmıştı; VideoSandbox "yetim ffmpeg" bir kez paralel G38/G39 koşusundan sahte KALDI verdi, ikinci tam koşuda geçti.
- Render DEĞİŞMEDİ (RenderSandbox + EffectsSandbox altın kareleri geçti).

**Ne öğrendik?** Keyframe arası yumuşatmada iki anahtar arasındaki ilerleme `u` (0–1) bir eğriden geçirilir: `linear` düz, `smooth` ortada tam 0,5 olan S eğrisi, `exp` hızlı başlayıp yavaşlar; değer = v₀ + (v₁−v₀)·eğri(u). Hız (`speed`) zamana göre değişirse kaynakta nereye bakacağımız hız eğrisinin altındaki alandır: hız 2 iken 1000 ms'de 2×1000 = 2000 ms kaynak tüketilir; hız 1'den 3'e doğrusal artıyorsa alan bir yamuktur, (1+3)/2·1000 = 2000. Bu yüzden klibin zaman çizgisindeki süresi, alanın kaynak uzunluğuna ulaştığı andır. Kontrollerin gerçekten bir şey yakaladığını göstermek için "bilerek-boz" testleri bozuk girdinin düşmesini, sağlam girdinin geçmesini bekler.

### DEVAM NOTU (BM, 2026-10-30): ilk worker (Opus) oturum sınırında durdu, iş ağaçta yarım
Git'e bakıp ağaçtaki yarım işin üstüne devam et; hiçbir şeyi geri alma (git stash/checkout/reset YOK).
- **Ağaçta var (doğruluğu test edilmedi):** `MyProject.Engine\Model\` (AnimPaths, Animatable, ProjectModel, Timeline), `Commands\TimelineCommands.cs`, `Commands\CommandRegistry.Timeline.cs`, ProjectDocument*.cs, ProjectMigrations, ProjectDescriber, EditorSession değişiklikleri. Engine derleniyordu.
- **EKSİK 1 — derleme kırık:** `tools\EngineSandbox\Program.cs:53-60`, yazılmamış `T21_MigrationV1, T22_Animatable, T23_SpeedIntegral, T24_ClipCommands, T25_KeyframeAndMisc, T26_Determinism, T27_ActiveAt, T28_BreakOnPurpose` metotlarını çağırıyor (8 CS0103; çözümdeki TEK derleme hatası). Worker bunları yeni bir partial dosyaya yazacaktı, dosya diskte yok. Önce bunları yaz: G39'un check.ps1'i de bu yüzden kalıyor.
- **EKSİK 2 — sahiplik dışı 4 düzeltme (BM izin verdi, HİÇBİRİ yapılmadı):** effects izini `kind` ile bul, sourcePath için `media[0].sourcePath`. (a) `tools\RenderSandbox\Program.cs` T08 (`json["tracks"][0]…` ve beklenen yol `tracks[0].items[0].effect` → v2'de effects izi 1. sırada) ve ~607 `media.sourcePath`; (b) `tools\ExportUiSandbox\Program.cs` ~510 aynı tracks[0] kalıbı; (c) `tools\McpSandbox\Program.cs:107` `media.sourcePath`; (d) `tools\vfxmcp\VfxTools.cs:470-476` ProjectJson: yalnız effects izlerinin öğeleri dönsün, klipler karışmasın; `media` artık dizi. (a)(b)(c) dosyalarında yalnız bu satırlara dokun; raporda "sahiplik dışı, BM izniyle" diye listele.
- **EKSİK 3:** `docs\PROJE_BICIMI.md` yok. **EKSİK 4:** check.ps1 ve bu rapor. Eski v1 kontrollerinin EngineSandbox'ta uyarlanması yarımdı: gözden geçir.
- Prompttaki "AYNI ANDA 2 worker" kuralını koru; hangi oturumların çalıştığını BM başlatırken söyler.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay (BM, 2026-11-03; commit bekliyor). BM strict check.ps1 tek başına: çıkış 0, 13 sandbox, 362 sn. Kod: `doc.Media` uyumluluk özelliği ilk video medyasını verir; Animatable saf/belirlenimli (System.Random yok; EditorSession'daki Random M1'den, tohum atama). Render değişmedi (altın kareler geçti). 4 sahiplik dışı düzeltme BM izniyle. Not: ilk Opus worker oturum sınırında yarım bıraktı, Sonnet bitirdi (K-034).
