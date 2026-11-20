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
| `list_effects` | `effectsDir?` | Efekt kataloğu (kod, parametre aralıkları, zarf); klasör verilirse `user/<kod>` efektleri de |
| `list_curves` | — | Eğri kataloğu (35 ad + özel `cubic-bezier` yazımı: ad, aile, tür, Türkçe açıklama); zarf `attackCurve`/`curve`/`holdCurve` ve `setKeyframe.ease` adları buradan; `vfxcli curves` ile aynı |
| `list_text_styles` | — | Hazır yazı stilleri (Altyazı, Başlık, Kelime vurgusu, Kutulu, Neon, Alt bant: ad, açıklama, `style`), yazı tipleri (Inter, NotoSans, Anton, BebasNeue) ve `style` alan adları; `applyTextStyle` adları buradan; `vfxcli text-styles` ile aynı (G44). Yazı komutları `list_commands`'ta |
| `new_project` | `project, video, force?, effectsDir?, cacheDir?` | Videoyu içe aktarır (önbellekli) + boş `.vfxproj` yazar (`media.sourcePath` = orijinal video; `vfxcli new` ile aynı) |
| `describe_project` | `project, effectsDir?` | Metin özeti + öğe listesi JSON'u (`fx_1`…) |
| `apply_commands` | `project, commands, dryRun?, effectsDir?` | Tek komut ya da dizi (ATOMİK); başarıda dosyayı atomik kaydeder. Hata varsa dosya değişmez |
| `render_frame` | `project, atMs, height? (360, en çok 1080), effectsDir?` | Kareyi efektlerle çizer, **PNG görüntü** olarak döndürür; `%TEMP%\vfxmcp\` altına da kaydeder |
| `check_effect` | `sksl` | Efekt metnini ayrıştırır, derler, 1080p ağırlık tahmini verir (`vfxcli check-effect` ile aynı JSON) |
| `export_video` | `project, out, height?, audio?, effectsDir?` | mp4 yazar; ilerleme bildirimi (`notifications/progress`) gönderir, iptale uyar (yarım dosya silinir) |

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
- `export_video`: `fromMs`/`toMs` (kısmi render), `crf` (0–51), `preset` (`reels`|`tiktok`|`youtube`), `limiter` (boolean; preset'te varsayılan true).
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
