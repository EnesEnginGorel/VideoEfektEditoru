# vfxmcp — editörü yapay zekâyla kullanmak (MCP sunucusu)

`vfxmcp`, Video Efekt Editörü'nü **Model Context Protocol** üzerinden yapay zekâ asistanlarına (Claude Code, Claude Desktop…) açan küçük bir sunucudur.
Asistan, formdaki ve `vfxcli`'deki **aynı** `EditorSession` komutlarıyla proje oluşturur, efekt ekler, kareyi PNG olarak **görür** ve videoyu dışa aktarır.
Sen "3. saniyeye sarsıntı koy" dersin; asistan aracı çağırır, sonucu görür, gerekirse düzeltir.

Exe: `C:\Proje\tools\vfxmcp\bin\Debug\net48\vfxmcp.exe` · Taşıma: stdio (stdin/stdout'ta satır başına bir JSON-RPC 2.0 mesajı) ·
Protokol katmanı: resmî C# SDK'sı `ModelContextProtocol.Core` 2.3.0 · Protokol sürümü: `2025-06-18`.

## Kurulum

```powershell
dotnet build MyProject.sln          # ya da yalnız: dotnet build tools\vfxmcp\vfxmcp.csproj
```
ffmpeg ve ffprobe PATH'te olmalı (editörün kendisi gibi).

### Claude Code
```powershell
claude mcp add vfx -- C:\Proje\tools\vfxmcp\bin\Debug\net48\vfxmcp.exe
```
Sonra Claude Code içinde `/mcp` ile `vfx` sunucusunun bağlı olduğunu ve 8 aracı gör.

### Claude Desktop
`%APPDATA%\Claude\claude_desktop_config.json`:
```json
{
  "mcpServers": {
    "vfx": {
      "command": "C:\\Proje\\tools\\vfxmcp\\bin\\Debug\\net48\\vfxmcp.exe"
    }
  }
}
```
Claude Desktop'ı yeniden başlat.

## Araçlar

| Araç | Argümanlar | Ne yapar |
|---|---|---|
| `list_commands` | — | Proje komutları (ad, açıklama, argüman şeması); `vfxcli commands` ile aynı |
| `list_effects` | `effectsDir?` | Efekt kataloğu (kod, parametre aralıkları, zarf); klasör verilirse `user/<kod>` efektleri de; G53: `transitions` alanında klip arası geçişler (efektten ayrı) |
| `list_curves` | — | Eğri kataloğu (35 ad + özel `cubic-bezier` yazımı: ad, aile, tür, Türkçe açıklama); zarf `attackCurve`/`curve`/`holdCurve` ve `setKeyframe.ease` adları buradan; `vfxcli curves` ile aynı |
| `list_text_styles` | — | Hazır yazı stilleri (Altyazı, Başlık, Kelime vurgusu, Kutulu, Neon, Alt bant: ad, açıklama, `style`), yazı tipleri (Inter, NotoSans, Anton, BebasNeue) ve `style` alan adları; `applyTextStyle` adları buradan; `vfxcli text-styles` ile aynı (G44). Yazı komutları `list_commands`'ta |
| `new_project` | `project, video, force?, effectsDir?, cacheDir?` | Videoyu içe aktarır (önbellekli) + boş `.vfxproj` yazar (`media.sourcePath` = orijinal video; `vfxcli new` ile aynı) |
| `describe_project` | `project, effectsDir?` | Metin özeti + öğe listesi JSON'u (`fx_1`…) |
| `apply_commands` | `project, commands, dryRun?, effectsDir?` | Tek komut ya da dizi (ATOMİK); başarıda dosyayı atomik kaydeder. Hata varsa dosya değişmez |
| `render_frame` | `project, atMs, height? (360, en çok 1080), effectsDir?` | Kareyi efektlerle çizer, **PNG görüntü** olarak döndürür; `%TEMP%\vfxmcp\` altına da kaydeder |
| `check_effect` | `sksl` | Efekt metnini ayrıştırır, derler, 1080p ağırlık tahmini ve `passCount` (geçiş sayısı) verir (`vfxcli check-effect` ile aynı JSON) |
| `export_video` | `project, out, height?, audio?, effectsDir?` | mp4 yazar; ilerleme bildirimi (`notifications/progress`) gönderir, iptale uyar (yarım dosya silinir) |
| `analyze` | `input, force?, cacheDir?` | (G45) Sesi/görüntüyü bir kez analiz edip `analysis.json` yazar (önbellekli): vuruşlar + BPM + güven, onset, sessizlik, LUFS, sahne kesmesi. `input` = proje ya da video/ses dosyası |
| `beats` | `input, minStrength?, accentsOnly?, every?, media?, addMarkers?, label?, place?, offsetMs?, minConfidence?, effectsDir?, cacheDir?` | (G45) Müziğin vuruşları (`{atMs, strength, downbeat, accent}`, BPM, güven; projede proje zamanı). `place:"flash"` (+ `every:2`) vuruşlara efekti TEK atomik adımda koyar ve kaydeder; `addMarkers:true` işaret koyar. Güven < 0,3 → `LOW_CONFIDENCE` (`minConfidence:0` ile zorlanır) |
| `silence` | `input, thresholdDb?, minMs?, media?, cacheDir?` | (G45) Sessiz aralıklar (varsayılan −35 dB, 400 ms) — yalnız öneri, kesme uygulanmaz |
| `loudness` | `input, media?, cacheDir?` | (G45) Entegre LUFS, LRA, gerçek tepe dBTP, 1 sn'lik seri, en yüksek an |
| `lint` | `project, fast?, effectsDir?` | (G45) Proje denetimi: art arda efekt, 60 sn'de tekrar, saniyede > 3 flaş (ışığa duyarlılık), boşluk, tekdüze süre; `fast:false` ayrıca ≤ 480p render eder (ilk/son kare siyah, donmuş görüntü, çıktı ses yüksekliği/tepe). `ok:false` yalnız `error` varsa |
| `moments` | `project, count?, sheet?, cols?, height?, effectsDir?, cacheDir?` | (G45) En önemli N an + nedenleri; `sheet:true` ise aynı anları contact sheet PNG olarak da döndürür |
| `key_color` | `project, clip, atMs?, cacheDir?` | (G63) Renk anahtarı için ZEMİN RENGİNİ tahmin eder: klibin efektsiz karesinin kenar şeridinde en sık görülen renk → `{ok, clip, atMs, color, coverage, confidence, warning?}`; projeyi değiştirmez |

Zaman çizgisi (G43): `apply_commands` içinde `removeTrack` (`{"id":"trk_a2"}`, yalnız boş iz) ve `moveKeyframe` (`{"id":"cl_2","fromMs":600,"toMs":800}`; `path` verilmezse o andaki bütün yollar, değer/eğri korunur); ikisi de `list_commands`'ta kendiliğinden görünür.
G43-b: `trimClip` isteğe bağlı `keepContentAnimation: true` alır — baş kırpmada (`inMs` değişirken) klibin keyframe'leri ve klip içi efektleri kaynak içeriğe göre yerinde kalır; varsayılan `false` (eski davranış).

İz kilidi/gizleme (G43-c): `apply_commands` içinde `setTrack` artık `locked` (her iz türü) ve `hidden` (ses izi hariç) alır; kilitli izdeki öğeyi değiştiren komut `TRACK_LOCKED` hatası döner (`hint`: kilidi açan komut). İkisi de yalnız true iken belgeye yazılır (eski projeler bayt bayt aynı).
Ses (G42): `apply_commands` içinde `setTrack` — `{"id":"trk_a1","volume":0.6,"muted":false,"solo":true}` (video/ses izinin düzeyi 0–2, sessiz, solo; `list_commands`'ta kendiliğinden görünür). `export_video` çok klipli projede sesi karıştırıcıyla yazar; keyframe'li hızlı klip susar ve `warnings`'te `AUDIO_SPEED_KEYFRAMED` döner.

Hızlı stil ve zar (G57-A): `apply_commands` içinde `applyStyle` — `{"id":"fx_3","style":"Altın yağmur"}` (stil adları `list_effects` çıktısında efektin `styles` alanındadır; seçim parametreleri `choices`, tamsayılar `isInt`, gelişmiş olanlar `group`, zar aralığı `dice`, ekran noktaları `handles` ile gelir) ve `randomizeParams` — `{"id":"fx_3","seed":12}` (aynı tohum aynı değerler; tek geri al adımı).

Her sonuç: `content[0]` bir satır insan özeti, `content[1]` makinece okunur JSON (`"ok": true/false`), `render_frame`'de `content[2]` PNG görüntü.
Hatalarda `isError: true` ve `{"ok":false,"errors":[{"code","message","hint","path"}]}` — `vfxcli` ile aynı kodlar (`UNKNOWN_EFFECT`, `OUT_OF_RANGE`…);
`hint` düzeltmeyi söyler (`"bunu mu demek istediniz: 'shake'?"`), `path` hatalı yeri gösterir (`batch[1].args.effect`).

Kurallar:
- **Yollar tam yol olmalı** (`C:\...`): sunucunun çalışma klasörü asistanınkinden farklıdır. Göreli yol `INVALID_VALUE` döner.
- Zamanlar milisaniye tamsayı (`startMs`, `atMs`). Komutların biçimi `list_commands`'ta, efekt kodları `list_effects`'te.
- G84: müziğe göre zaman için `apply_commands` içinde ms yerine `"beat:3.5"`, `"bar:4"`, süre için `"beats:2"` yazılır (önce `analyze`); belgeye ms yazılır. Ayrıntı: [VFXCLI.md](VFXCLI.md) "G84".
- Araç çağrıları **sırayla** çalışır (aynı dosyaya iki yazım yarışmasın); uzun dışa aktarma sürerken diğer çağrılar bekler.

## Örnek konuşma

> **Sen:** `C:\Videolar\klip.mp4` için proje aç, 3. saniyeye sarsıntı koy, kareyi göster.
>
> **Asistan** → `new_project {"project":"C:\\Videolar\\klip.vfxproj","video":"C:\\Videolar\\klip.mp4"}`
> → `apply_commands {"project":"C:\\Videolar\\klip.vfxproj","commands":{"command":"addEffect","args":{"effect":"shake","startMs":3000}}}` (sonuç: `createdIds: ["fx_1"]`)
> → `render_frame {"project":"C:\\Videolar\\klip.vfxproj","atMs":3100}` → kareyi görür.
>
> **Asistan:** "Sarsıntı 3,0 sn'de başlıyor; 3,1 sn'deki karede görüntü sağa kaymış ve hafif büyümüş. Daha sert olsun mu?"
>
> **Sen:** Evet, iki katı.
>
> **Asistan** → `apply_commands {..., "commands":{"command":"setParam","args":{"id":"fx_1","name":"amplitude","value":24}}}` → `render_frame` → `export_video {..., "out":"C:\\Videolar\\klip_fx.mp4","height":720}`

Asistan bir efekt adını yanlış yazarsa (`"shak"`) hiçbir şey kaydedilmez; hata `bunu mu demek istediniz: 'shake'?` der ve asistan kendisi düzeltir.

## Editörle birlikte kullanım
Editörde `.vfxproj` açıkken asistan aynı dosyaya `apply_commands` ile yazarsa editör dosyanın dışarıda değiştiğini görür ve projeyi **canlı yeniden yükler** (G26).
Böylece asistan çalışırken sonucu editörün zaman çizgisinde ve önizlemesinde izlersin. Dosya her kayıtta atomik yazılır (yarım dosya okunmaz).

## Güvenlik
- Sunucu **yalnız verilen yollara** yazar: `new_project` yalnız `.vfxproj`, `export_video` yalnız `.mp4` uzantılı, açıkça verilen tam yola; ayrıca kareler `%TEMP%\vfxmcp\`
  ve içe aktarma önbelleği. Var olan proje dosyası `force: true` olmadan ezilmez. Başka dosya silmez, ağa bağlanmaz.
- Efektler (SkSL) GPU/CPU'da çalışan saf matematik kodudur: dosya, ağ ya da işletim sistemi erişimleri **yoktur**; en kötü durumda yavaş çalışır
  (`check_effect` ağırlığı önceden söyler).
- Sunucu, asistanın yetkisiyle çalışır: asistana hangi klasörleri kullanacağını sen söylersin. Claude Code her araç çağrısında izin sorar (izin ayarlarına göre).

## Geliştirici notları
- Kod: `tools\vfxmcp\` (`Program.cs` protokol/stdio, `VfxTools.cs` araçlar ve şemalar, `ToolArgs.cs` argüman denetimi). Engine'i doğrudan kullanır.
- **stdout yalnız protokol:** protokol akışı açıldıktan sonra `Console.Out` ve sürecin stdout tutamacı stderr'e yönlendirilir; günlükler stderr'e
  (`[vfxmcp 12:00:00] ...`). Böylece başıboş bir `Console.WriteLine` ya da çocuk ffmpeg süreci protokolü bozamaz.
- net48 + SDK: `App.config`'te `System.Runtime.CompilerServices.Unsafe` yönlendirmesi gerekir (SDK 6.x getirir, SkiaSharp 4.0.4.1 ister; yoksa
  `SKObject` başlatılamaz).
- Test: `dotnet run --project tools\McpSandbox --no-build` — exe'yi çocuk süreç olarak başlatıp gerçek istemci gibi konuşur (`check.ps1` içinde).
- Elle deneme: `npx @modelcontextprotocol/inspector C:\Proje\tools\vfxmcp\bin\Debug\net48\vfxmcp.exe`.

Katman komutları (G57-B): `apply_commands` içinde `fitClip` (`{"id":"cl_1","mode":"fit|fill"}`), `applyAnimation` (`{"id":"cl_1","preset":"fade|slideLeft|slideRight|slideUp|slideDown|zoomIn|zoomOut|spin|bounce|kenBurns","kind":"in|out","durationMs":500}`) ve `setClip`/`setText`/`setItem` için `"blend"` (`normal, screen, add, multiply, overlay, softlight, darken, lighten`).

## G65: yapay zekâ ile hızlı kurgu (vfxcli ile aynı Engine kodu; ayrıntı: [VFXCLI.md](VFXCLI.md))
- `export_video`: `fromMs`/`toMs` (kısmi render), `crf` (0–51), `preset` (`reels`|`tiktok`|`shorts`|`youtube`), `limiter` (boolean; preset'te varsayılan true).
- `new_project`: `empty:true` (+ `aspect`/`width`/`height`/`fps`/`durationMs`) video vermeden boş proje açar.
- `contact_sheet` (yeni araç): `atMs:[3000,18300]` ya da `everyMs:2000` (en çok 48 kare), `cols`, `height`; tek PNG ızgarası görüntü olarak döner, `frames:[{atMs,frameIndex}]` listelenir.
- `apply_commands`: Batch'te `"as":"c1"` / `"$c1"` takma adı. Örnek — tek çağrıda klip ekle (as v1) → ona efekt koy → yazı koy:
```json
{"project":"C:\p\proje.vfxproj","commands":[
 {"command":"addMedia","as":"m","args":{"path":"C:\p\foto.png","kind":"image","width":1080,"height":1920}},
 {"command":"addClip","as":"v1","args":{"media":"$m","startMs":0,"durationMs":5000}},
 {"command":"addEffect","args":{"effect":"shake","startMs":0,"clip":"$v1"}},
 {"command":"addText","args":{"text":"Merhaba","startMs":500,"durationMs":3000}}]}
```
  Sonuçta `aliases` ve `results[i].as` döner. `addEffect`/`setItem` `durationMs`/`untilEnd`, `applyAnimation` `kenBurns` `amount`/`direction` alır.

## Önbellek klasörü: `VFX_CACHE_DIR`
Sunucu çalışma kopyalarını ve üretilen sesleri (müzik, ses efekti) varsayılan olarak uygulamanın önbelleğine (`%LOCALAPPDATA%\VideoEfektEditoru`) yazar.
`VFX_CACHE_DIR` ortam değişkeni verilirse bunlar `<klasör>\media` ve `<klasör>\sfx` altına gider (testler, yalıtılmış oturumlar).

## G45: videoyu "duymak" — analiz araçları (vfxcli ile aynı Engine kodu; biçimler: [ANALIZ.md](ANALIZ.md), alt komutlar: [VFXCLI.md](VFXCLI.md))
Altı araç: `analyze`, `beats`, `silence`, `loudness`, `lint`, `moments` (toplam 17 araç). Sonuç JSON'ları vfxcli çıktılarıyla birebir aynıdır. `input` bir proje (`.vfxproj`) ya da video/ses dosyası, **tam yol**.
Analiz `analysis.json` olarak çalışma kopyasının yanında önbelleklenir; araçlar eksikse analizi kendileri alır (uzun videoda ilk çağrı birkaç saniye sürebilir), ikinci çağrı ≤ 200 ms.

**Uçtan uca örnek — "müziğin her ikinci vuruşuna flaş":**
1. `new_project` (video ya da müzikli klip) → `beats {"input":"C:\p\proje.vfxproj"}`: `source.bpm`, `source.confidence`, `beats[]` — önce **güveni oku** (`lowConfidence:true` ise vuruş yok/belirsiz).
2. `beats {"input":"C:\p\proje.vfxproj","place":"flash","every":2}` → efektler vuruştan 40 ms önce (`offsetMs`, varsayılan −40) başlar, TEK atomik adım, kaydedilir; `createdIds` döner. Efekt kodu `list_effects`'ten (`flash`).
3. `lint {"project":"C:\p\proje.vfxproj","fast":true}` → `flash_rate`/`stacked_effect`/`repeated_effect` bulguları; her bulgunun `message`'ı nasıl düzelteceğini söyler (ör. `every:4` ile seyrelt).
4. `contact_sheet` ya da `moments {"project":"…","count":6,"sheet":true}` ile gözle kontrol; kurgu bitince `lint` (`fast` verilmez) ve `export_video`.

**Hata kodları (makine okur):** `LOW_CONFIDENCE` (vuruşsuz ses; `minConfidence:0` zorlar), `NO_AUDIO` (ses izi yok), `UNKNOWN_EFFECT` (hiçbir şey eklenmez, dosya değişmez), `OUT_OF_RANGE` (`every` 1–16, `thresholdDb` −120..0, `minMs` 50–600000, `count` 1–48),
`UNKNOWN_ARG` (yazım hatası → "bunu mu demek istediniz"). `silence` yalnız öneri verir: **kesme uygulanmaz**, kullanıcı onayı gerekir. `lint` aracı çalıştıysa `isError:false` döner; projede `error` bulgusu varsa JSON'da `"ok": false` olur.

## G68: klip zamanı (kare dondurma, ters oynatma, hız rampası)
Yeni araç yok: `apply_commands` ile `freezeFrame`, `applySpeedRamp` ve `setClip {"reverse":true}` (şemalar `list_commands` çıktısındadır). "2. saniyede 0,5 sn dondur, sonra ters oynat":
`[{"command":"freezeFrame","args":{"id":"cl_1","atMs":2000,"durationMs":500}},{"command":"setClip","args":{"id":"cl_2","reverse":true}}]`
(tek klipli projede `freezeFrame` sağ parçaya `cl_2`, donmuş parçaya `cl_3` kimliğini verir; başka projede dönen `createdIds` = [donmuş, sağ] sırasını okuyun). Yavaşla-hızlan: `applySpeedRamp {"id":"cl_1","ramp":"slowFast"}` (rampalı klipte ses çalınmaz).
Ters klipte ilk `render_frame`/`render` ters kopyayı hazırladığı için birkaç saniye uzun sürebilir. Ayrıntı: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G68".

## G46: niyet komutları
`apply_commands` ile gönderilen dört niyet komutu LLM'in ilk tercihi olmalıdır (sunucu yönergesi ve araç açıklaması bunu söyler): `placeOnBeats` (her vuruşa efekt/paket), `alignToBeats` (vuruşa hizala), `cutSilences` (sessizliği kes; önce `dryRun`), `setPlatform` (reels/tiktok/shorts/youtube/square/portrait45 + güvenli alan). "Her 2 vuruşa flaş + sarsıntı, 9:16" = tek `apply_commands` çağrısı: `[{"command":"placeOnBeats","args":{"effect":"flash","every":2}},{"command":"placeOnBeats","args":{"effect":"shake","every":2}},{"command":"setPlatform","args":{"preset":"reels"}}]`. Önce `analyze` aracı çalışmalıdır; yoksa `ANALYSIS_MISSING` hatası ipucuyla döner. Ayrıntı: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G46".

## G69: darbe karesi ve vuruşta geçiş
Yeni araç yok: `apply_commands` ile iki niyet komutu daha (ayrıntı: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G69").
- "Her 4 vuruşta kaydırma geçişi" (önce `analyze`): `[{"command":"placeTransitionsOnBeats","args":{"transition":"push","every":4}}]`
- "3,2 sn'de darbe karesi": `[{"command":"hitFrame","args":{"atMs":3200}}]` (isteğe bağlı `text`, `look`, `freezeMs`, `freeze`).
- **G71:** "müziği kaydırmadan darbe karesi": `[{"command":"hitFrame","args":{"atMs":3200,"ripple":false}}]`. `freezeFrame` de `ripple:false` alır: donmuş parça klibin devamının üstüne yazar, proje süresi değişmez.

## G63: arka planı kaldır (renk anahtarı) — `key_color` (toplam 18 araç)
"Yeşil perdeyi kaldır, arkasına şu videoyu koy" gibi isteklerde: önce `key_color {"project":"…","clip":"cl_2"}` (zemin rengi + güven), sonra `apply_commands` ile TEK Batch:
`[{"command":"addEffect","as":"ck","args":{"effect":"colorkey","clip":"cl_2","startMs":0,"untilEnd":true}},{"command":"setParam","args":{"id":"$ck","name":"keyColor","value":"#00B140"}}]`
(`untilEnd:true` = klip sonuna kadar, klip uzatılınca/kırpılınca uyar). `colorkey` YALNIZ klibe eklenir; efekt izine eklenirse tüm tuval saydam olur (`lint` → `COLORKEY_ON_TRACK`). Altına başka bir video/foto klibi konmalıdır (`addClip`; aynı anda çakışan klip yeni üst iz açar).
Sonra `contact_sheet`/`render_frame` ile gözle kontrol; `colorkey` parametreleri `tolerance`, `softness`, `spill`, `mode` (Otomatik·Renk·Parlaklık), `invert`, `view` (Sonuç·Maske·Önce). Biçim: [EFEKT_YAZMA.md](EFEKT_YAZMA.md) §16.

## G59: üretici katman (videosuz, formülle çizilen)
Yeni araç yok (araç sayısı 18). `list_effects` aracına isteğe bağlı `generators: true` verilirse yanıtta `generators` dizisi de döner (kod, ad, açıklama, varsayılan karışım, parametreler): `gradient`, `meshgrad`, `pattern`, `noise`, `plasma`, `aurora`, `lensflare`, `solid`. Üretici `addEffect` ile DEĞİL `addGenerator` komutuyla eklenir; tür `setGenerator` ile değişir.
"9:16 videosuz tanıtım yap" isteği: `new_project {"project":"…","empty":true,"aspect":"9:16","durationMs":5000}` → `apply_commands`:
`[{"command":"addGenerator","args":{"generator":"gradient","durationMs":5000}},{"command":"addGenerator","args":{"generator":"lensflare","durationMs":5000}},{"command":"addText","args":{"text":"Merhaba","startMs":0,"durationMs":5000}}]`
→ `contact_sheet` ile gözle kontrol. Hareketli klip ve yazıya kamera izi: `setMotionBlur {"amount":0.8}` (G101). Ayarlar üretici öğesinin `fx_N` kimliğiyle (`setParam`, `setKeyframe`, `setModulator`). Ayrıntı: [VFXCLI.md](VFXCLI.md) "G59", [PROJE_BICIMI.md](PROJE_BICIMI.md) "G59".

## G72: işarete ad ver (`setMarker`)
Yeni araç yok: `apply_commands` ile `setMarker {"id":"mk_1","label":"Nakarat"}` (şema `list_commands` çıktısındadır). `label: ""` adı kaldırır. Bölüm adı koymak için `[{"command":"addMarker","args":{"atMs":8000,"label":"Nakarat"}}]` de olur.

## G70: "Güç" üst sınırı (`intensityMax`)
Yeni araç yok. `list_effects` çıktısında Güç'ün 4'ten önce doyduğu efektlerde `intensityMax` alanı vardır (alan yoksa 4). `apply_commands` ile bunun üstünde `intensity` verilirse komut yine uygulanır ve yanıtın `warnings` dizisinde `INTENSITY_SATURATED: …` döner: Güç'ü artırmak yerine efektin parametrelerini artırın.

## G76: kodla ses efekti — `list_sfx` (toplam araç sayısı bir artar)
`list_sfx` (argümansız): ses efekti türleri (whoosh, impact, riser, downlifter, bassdrop, glitch, shutter, swoosh_rev), her birinin "kulağa nasıl gelir / hangi matematik" açıklaması, varsayılan süresi, kesmeye göre yerleşimi (`placement`) ve ayarları (durationMs, pitch, tone, intensity, pan: min/max/varsayılan); `vfxcli sfx list` ile aynı.
Sesi eklemek `apply_commands` ile: `addSfx {kind, atMs, params?, seed?, volume?, track?}` ya da niyet komutu `placeSfxOnCuts {kind, on:"cuts"|"transitions"|"markers"|"beats", …}` (şemalar `list_commands`'ta). Ses telifsizdir, tohumdan üretilir; medyada `synth` tarifi saklanır (dosya yoksa yeniden üretilir). Dinlemek için `vfxcli sfx render`. Ayrıntı: [VFXCLI.md](VFXCLI.md) "G76", [PROJE_BICIMI.md](PROJE_BICIMI.md) "G76".

## T5-1: kodla müzik — `list_music` (toplam araç sayısı bir artar)
`list_music` (argümansız): müzik tarzları (`phonk`, `trap`), tempo aralıkları ve varsayılanları, ayarlar ve bölüm sırası; `vfxcli music list` ile aynı.
Müziği eklemek `apply_commands` ile: `addMusic {style, atMs?, bpm?, key?, seed?, durationMs?, energy?, volume?, track?}` (şema `list_commands`'ta).
Parçanın vuruş/bölüm/drop analizi hazır gelir: hemen ardından `"beat:8"`, `placeOnBeats`, `placeSfxOnCuts on=beats` kullanılabilir. Ayrıntı: [VFXCLI.md](VFXCLI.md) "T5-1".

## G94: katmanlar — `layer` ve `moveToLayer` (araç sayısı değişmez)
`apply_commands` ile: `addEffect`/`placePack`/`placeCombo` `"layer":"free"` (boş katmana koy) ve `moveToLayer {ids, track | newTrackAt | direction, deltaMs?}` (öğeyi katmanlar arasında taşı); şema `list_commands`'ta.
Bir efekt yalnız altındaki katmanları etkiler: üstteki video etkilenmesin istiyorsanız efekti onun altına alın (`direction:"down"`). Kurallar: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G94".

## G89: kombo — `placeCombo` (araç sayısı değişmez)
`apply_commands` ile: `placeCombo {atMs, content, label?, sourcePackId?}`. `content` = efekt + yazı + ses efekti içeriği ([PAKET_BICIMI.md](PAKET_BICIMI.md) "`content`"); şema `list_commands`'ta.

## G95: vuruş grubu — `placeOnBeats` `layer`, `replaceGroup`, `dryRun` (araç sayısı değişmez)
`apply_commands` ile `placeOnBeats {"effect":"flash","every":2,"layer":"free"}`: konanlar tek grup ve tek katman olur. "Bunu her 4 vuruşa çevir" = `{"replaceGroup":"gr_1","every":4}`; "hepsini hafiflet" = `{"replaceGroup":"gr_1","intensity":0.5}`. Tek tek silip yeniden koymayın.
Komutun kendi `"dryRun":true` seçeneği belgeyi değiştirmez; sonuçta `beatPlans` (yerler, atlananlar ve nedenleri, `editedCount`) döner. `editedCount` > 0 ise yeniden dizmek elle yapılan ayarları siler: önce kullanıcıya sorun. Hangi grupların yeniden dizilebildiği `describe_project` özetinde yazar. Kurallar: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G95".

## G99: elle tempo — `setTempo` (araç sayısı değişmez)
`apply_commands` ile `setTempo {"media":"md_1","bpm":180}`: otomatik tempo yanlışsa (kullanıcı "vuruşlar tutmuyor" diyorsa ya da BPM'i biliyorsa) önce bunu çalıştırın, sonra vuruş komutlarını. `firstBeatMs` verilmezse motor bulur.
Sonuçta `tempos` döner: `alternativeFirstBeatMs` varsa başlangıç belirsizdir, kullanıcıya dinletip sorun; `staleGroups` doluysa o grupları `placeOnBeats {"replaceGroup":"gr_1"}` ile yeniden dizin. `{"media":"md_1","clear":true}` otomatiğe döner. Kurallar: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G99".

## G106: `replaceClipMedia`, `removeMedia`, yazıda `splitAt` (araç sayısı değişmez)
Klibin videosunu değiştirmek için klibi silip yeniden kurmayın: `apply_commands` ile `addMedia` (`"as":"y"`) + `replaceClipMedia {"id":"cl_1","media":"$y"}`; efektler, geçişler ve grup kalır. Sonuçta `replacedClips` (eski ve yeni süre) döner; `shortened` true ise yeni dosya kısadır ve klibin arkasında boşluk vardır, kullanıcıya söyleyin.
Kullanılmayan medya: `removeMedia {"id":"md_2"}`. Yazı bölme: `splitAt {"id":"tx_1","atMs":1500}`. Kurallar: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G106" ve "`splitAt` kuralı".
