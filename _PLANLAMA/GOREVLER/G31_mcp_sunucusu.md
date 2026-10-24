# G31 · MCP sunucusu (tools\vfxmcp): LLM'ler editörü araçlarla kullanır

| Alan | Değer |
|---|---|
| Dalga | M2-1 (G26…G34 paralel) |
| Bağımlılık | M1 ✅ |
| Boyut | orta-büyük |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
Önce C:\Proje\_PLANLAMA\GOREVLER\_M2_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G31'sin. Sonra oku: C:\Proje\docs\VFXCLI.md, C:\Proje\tools\vfxcli\Program.cs (aynı işleri yapan komut satırı yüzü — kalıbın bu),
C:\Proje\MyProject.Engine\EditorSession.cs, Commands\CommandRegistry.cs, Render\RenderService.cs, Render\EffectTrial.cs.

## Görev
Öğrenci editörü kendi LLM'leriyle (Claude Code, Claude Desktop…) kullanmak istiyor (K-016/K-020). Model Context Protocol sunucusu yaz: `tools\vfxmcp`
(net48, x64, Exe, C# 7.3), stdio taşıması, Engine'i doğrudan kullanır (vfxcli'yi çağırmaz, vfxcli'ye DOKUNMA — G32'nin). Böylece LLM proje oluşturur, komut uygular,
kareyi PNG olarak GÖRÜR ve dışa aktarır. G26 aynı anda editöre "dosya dışarıda değişince canlı yükle" ekliyor: MCP .vfxproj'u yazınca açık editör onu gösterecek.

### Kütüphane
- Resmî C# SDK: NuGet `ModelContextProtocol` (2.3.0 netstandard2.0 içeriyor — BM nuspec'ten doğruladı; net48'de derlenmeli). Önce dene: restore + basit
  "ping" aracıyla derle ve stdio'da initialize/tools/list çalışıyor mu bak. SDK net48'de çalışmazsa (bağımlılık/çalışma zamanı hatası) DUR, hatayı raporla ve
  B planına geç: JSON-RPC 2.0 over stdio'yu kendin yaz (Newtonsoft.Json; satır sınırlı JSON mesajları; initialize, tools/list, tools/call, ping;
  protocolVersion "2025-06-18"). Hangisini seçtiğini ve nedenini raporda yaz.
- TUZAK: stdout yalnız protokol mesajlarıdır. Hiçbir Console.WriteLine yok; günlük stderr'e. net48 stdin BOM tuzağı: Console.InputEncoding = new UTF8Encoding(false)
  ve Console.OutputEncoding aynı, ilk okumadan önce. PowerThrottling.DisableForCurrentProcess() Main başında (vfxcli gibi).

### Araçlar (adlar snake_case, her birinin açıklaması ve JSON şeması LLM'in tek başına doğru kullanacağı kadar açık; hatalar {code, message, hint, path})
- list_commands — EditorSession komut kaydı (ad, açıklama, argüman şeması).
- list_effects — katalog (yerleşik + `effectsDir` verilirse klasördeki kullanıcı .sksl'leri; vfxcli OpenEffects kalıbı).
- new_project {project, video, force?} — videoyu içe aktar (MediaImporter, önbellekli) + boş proje kaydet.
- describe_project {project} — metin özet + öğe listesi JSON.
- apply_commands {project, commands (tek komut ya da dizi), dryRun?} — Batch atomik; başarıda ProjectFile.Save (atomik); sonuç: her komutun sonucu, hatalar,
  yeni özet. Hata varsa dosya DEĞİŞMEZ.
- render_frame {project, atMs, height? (vars. 360)} — PNG'yi MCP image içeriği (base64, image/png) olarak döndür + %TEMP%\vfxmcp\ altına kaydedilen yol.
  LLM gerçekten kareyi görsün; 360p varsayılan (token tasarrufu), en çok 1080.
- check_effect {sksl} — EffectTrial: ayrıştır, derle, satır numaralı hatalar, 1080p ağırlık tahmini (vfxcli check-effect ile aynı JSON).
- export_video {project, out, height?, audio?} — RenderService Export; ilerleme MCP progress bildirimiyle (SDK destekliyorsa; yoksa yalnız sonuç); iptal isteğine uyar.
- Her araç başarısında kısa, makinece okunur JSON + bir satır insan özeti.

### Testler: tools\McpSandbox (yeni, argümansız, GEÇTİ/KALDI, TÜM KONTROLLER GEÇTİ, çıkış 0/1 — CLAUDE.md "Test")
- vfxmcp.exe'yi çocuk süreç olarak başlat (stdin/stdout borusu; ChildProcessJob kalıbıyla), initialize → tools/list (8 araç, şemalar geçerli JSON) →
  lavfi testsrc2 ile 2 sn 320x180 video üret → new_project → apply_commands (addEffect shake 500 ms) → describe_project'te fx_1 → render_frame 500 ms: dönen
  base64 PNG çözülüyor, 360p yükseklikte, efektsiz kareden farklı → hatalı komut (bilinmeyen efekt "shak") → hata kodu + "bunu mu demek istediniz: shake" ve
  dosya değişmedi → check_effect hatalı sksl → satır numarası doğru → export_video 240p → mp4 var, ffprobe süresi ≈ 2 sn.
- Çıktı %TEMP%\McpSandbox; ffmpeg PATH'te.
- İki projeyi de sln'ye ekle: `dotnet sln MyProject.sln add …` ve `dotnet sln MyProject.slnx add …` (yalnız sen; önce ve sonra `dotnet sln list`).

### docs\MCP.md (yeni)
- Ne işe yarar (3 cümle), kurulum: `dotnet build`, Claude Code'a ekleme komutu (`claude mcp add vfx -- C:\Proje\tools\vfxmcp\bin\Debug\net48\vfxmcp.exe`),
  Claude Desktop JSON örneği, araç tablosu, örnek konuşma ("3. saniyeye sarsıntı koy, kareyi göster"), editörle birlikte kullanım (dosya canlı yüklenir — G26),
  güvenlik notu (yalnız verilen dosya yollarına yazar; shader'lar dosya/ağ erişemez).

## Bitti sayılır
- [ ] check.ps1 çıkış 0 (McpSandbox dahil 13 sandbox; paralel sahte KALDI'ları ayır)
- [ ] McpSandbox'taki tüm adımlar GEÇTİ; stdout'a protokol dışı tek bayt yazılmıyor (testte ilk mesaj geçerli JSON-RPC)
- [ ] docs\MCP.md'deki `claude mcp add` komutu gerçek exe yolunu gösteriyor
- [ ] vfxcli ve Engine dosyaları değişmedi (git status)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur (değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, SDK mi kendi JSON-RPC mi ve neden, sorunlar,
tahminler, BM'den istekler) ve öğrenciye 3–6 cümle "Ne öğrendik?": MCP nedir, araç şeması neden LLM için "kullanım kılavuzu", neden render_frame görüntü döndürür.
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Engine'e dokunmuş mu (G26'nın)? Gerekiyorsa "BM'den istek"e yazmalıydı.
- İnceleme: gerçek Claude Code'a `claude mcp add` ile ekleyip bir tur dene (öğrenciyle).
- Paket bağımlılık zinciri net48'de büyük mü (Microsoft.Extensions.*)? Çıktı klasörü boyutu.

---

## WORKER RAPORU

### Değişen / yeni dosyalar (yalnız G31 sahipliği)
- YENİ `tools\vfxmcp\` — `vfxmcp.csproj` (net48, x64, Exe, C# 7.3), `Program.cs` (stdio + SDK kurulumu, araç çağrısı yönlendirme, ilerleme bildirimi),
  `VfxTools.cs` (8 araç: açıklama + JSON şeması + uygulama), `ToolArgs.cs` (argüman denetimi, "bunu mu demek istediniz", tam yol denetimi), `App.config` (binding redirect).
- YENİ `tools\McpSandbox\` — `McpSandbox.csproj`, `Program.cs` (exe'yi çocuk süreç olarak başlatan küçük MCP istemcisi + Job Object; 62 kontrol).
- YENİ `docs\MCP.md`.
- `MyProject.sln`, `MyProject.slnx` — iki proje `dotnet sln ... add --solution-folder tools` ile eklendi (önce 21 proje, sonra 23; mevcut "tools" klasörü kullanıldı).
- vfxcli ve Engine'e dokunulmadı (git status'taki Engine/vfxcli değişiklikleri G26/G32'nin).

### Bitti sayılır
- ✅ check.ps1 çıkış 0: `SONUC: TUM KONTROLLER GECTI (13 sandbox)` (McpSandbox dahil). Önceki iki koşu, paralel worker'ların çalışan EditorUiSandbox/EffectsSandbox
  süreçleri DLL'leri kilitlediği için DERLEME aşamasında kalmıştı (MSB3027; hata benim dosyamda değildi); diğerleri boşalınca tekrar koşuldu, geçti.
- ✅ McpSandbox tüm adımlar GEÇTİ (62): initialize (ilk stdout satırı '{', BOM yok, protocolVersion 2025-06-18) → tools/list (8 araç, şemalar geçerli, her özellikte
  type+description) → lavfi testsrc2 2 sn 320x180 → new_project (+ media.sourcePath, force/göreli yol reddi) → apply_commands addEffect shake (createdIds fx_1,
  komut başına sonuç) → describe_project fx_1 → render_frame 500 ms (image/png base64 çözülüyor, efektsizden farklı, height=90 → 160x90, 2000 → OUT_OF_RANGE,
  süre dışı → OUT_OF_RANGE) → "shak" → UNKNOWN_EFFECT + "bunu mu demek istediniz: 'shake'?" + path batch[1].args.effect + dosya bayt bayt aynı (atomik), dryRun,
  bilinmeyen argüman/araç önerisi → check_effect hatalı sksl satır 15 doğru, düzeltilmişi geçerli → export_video 240p (ffprobe ≈ 2 sn, notifications/progress
  bildirimleri, son %100) → EK: export iptali (notifications/cancelled → yarım dosya silindi, sunucu yanıt vermeye devam) → stdout'taki her satır JSON-RPC 2.0.
- ✅ docs\MCP.md: `claude mcp add vfx -- C:\Proje\tools\vfxmcp\bin\Debug\net48\vfxmcp.exe` (gerçek exe yolu).
- ✅ vfxcli ve Engine dosyaları bende değişmedi.

### SDK mi kendi JSON-RPC mi? → Resmî SDK (`ModelContextProtocol.Core` 2.3.0, netstandard2.0)
- Önce "ping" aracıyla denendi: net48'de derlendi, stdio'da initialize/tools/list/tools/call çalıştı → B planına gerek kalmadı.
- `ModelContextProtocol` yerine onun alt paketi `.Core` seçildi: aynı SDK, ama Microsoft.Extensions.Hosting/DI zincirini getirmiyor (bize gereken yalnız
  McpServer + StreamServerTransport). Araçlar SDK'nın yansıma tabanlı şema üretimiyle değil, alt düzey `ListToolsHandler`/`CallToolHandler` ile ve şemalar
  elle (Newtonsoft JObject) yazıldı: açıklamaları LLM için Türkçe ve örnekli tutmak + Engine'in Newtonsoft JSON'unu doğrudan kullanmak için.
- net48 sorunları ve çözümleri: (1) SDK `System.Runtime.CompilerServices.Unsafe` 6.0.3.0 getiriyor, SkiaSharp 4.0.4.1 istiyor, otomatik binding redirect
  üretilmedi → `SKObject` tür başlatıcısı patlıyordu; `App.config`'e elle redirect eklendi. (2) `ProgressNotificationValue` yalnız `init` ayarlayıcılı (C# 9) →
  ilerleme bildirimi `SendNotificationAsync("notifications/progress", JsonObject)` ile kuruldu.

### Tasarım notları
- stdout yalnız protokol: SDK'ya stdin/stdout akışı verildikten sonra `Console.SetOut(Console.Error)` + `SetStdHandle(STD_OUTPUT, stderr)` — başıboş Console.WriteLine
  ya da stdout'u yönlendirilmemiş çocuk ffmpeg bile protokolü bozamaz. Günlük stderr'de `[vfxmcp HH:mm:ss] ...`.
- Araç çağrıları SemaphoreSlim ile sırayla (Engine thread-safe değil; aynı .vfxproj'a iki yazım yarışmasın); iş Task.Run'da, Skia nesneleri çağrının içinde kalır.
- Yollar TAM yol olmalı (sunucunun çalışma klasörü LLM'inkinden farklı); new_project yalnız .vfxproj, export_video yalnız .mp4 yazar; var olan proje force olmadan ezilmez.
- Sonuç biçimi: content[0] bir satır özet, content[1] JSON (`ok`), render_frame'de content[2] image/png; hatada isError=true + `{ok:false, errors:[{code,message,hint,path}]}`.
- apply_commands: dizi = EditorSession Batch (atomik); "her komutun sonucu" için komutlar aynı başlangıç belgesinde tek tek yeniden oynatılıp `results[i].createdIds`
  verilir (yalnız bilgi; kaydedilen belge Batch'inki). `commands` metin olarak gelirse JSON'a çözülür (bazı istemciler böyle gönderiyor).
- Hepsine isteğe bağlı `effectsDir` (user/<kod>); new_project'e `cacheDir`. new_project `sourcePath`'i de verir (vfxcli new kalıbı).

### Prompttan sapmalar
- render_frame "360p yükseklikte": video 320x180 olduğu ve RenderService büyütmediği için varsayılan 360 → 180 çıkar; test bunu (min(360, video) = 180, 320x180) ve
  ayrıca height=90 → 160x90'ı denetliyor.
- "addEffect shake 500 ms → render_frame 500 ms": shake'in zarfı başlangıç anında 0 (attack 40 ms), kare efektsizle aynı çıkardı; efekt 400 ms'ye kondu, kare 500 ms'de.
- Ek test: export iptali (prompt "iptal isteğine uyar" diyordu).

### `git status --short` (benim dosyalarım)
```
 M MyProject.sln
 M MyProject.slnx
?? docs/MCP.md
?? tools/McpSandbox/
?? tools/vfxmcp/
```

### Sorunlar / tahminler
- Paralel koşularda derleme DLL kilidine takılıyor (başka worker'ın sandbox süreci açıkken). Kapı değil, ortam sorunu.
- Claude Code / Claude Desktop'ta elle denenmedi (yalnız McpSandbox'ın kendi istemcisiyle); protokol standart olduğu için çalışması beklenir. Öneri: `/mcp`'de 8 araç görünmeli.
- export_video sürerken diğer araçlar bekler (sıralı kilit); tek kullanıcı için yeterli.

### BM'den istekler
- README'ye docs\MCP.md bağlantısı (README bana ait değil).
- İsterseniz CLAUDE.md "Tuzaklar"a: "MCP SDK + SkiaSharp net48: Unsafe binding redirect elle (tools\vfxmcp\App.config)".

### Ne öğrendik?
MCP (Model Context Protocol), bir yapay zekâ asistanının dış programları "araç" olarak çağırabilmesi için ortak bir dildir: asistan stdin'den JSON-RPC mesajı gönderir,
sunucumuz Engine'i çalıştırıp cevabı stdout'tan döner. Araç şeması LLM için kullanım kılavuzudur: hangi argüman var, türü ne, aralığı ne, örnek ne — model kodu
göremez, yalnız bu açıklamayı okur; ne kadar açıksa o kadar az hata yapar, hata yaptığında da `hint` ("bunu mu demek istediniz: 'shake'?") kendini düzeltmesini sağlar.
render_frame'in görüntü döndürmesi en önemli kısım: efekt sonucu bir sayı değil, gözle görülen bir şeydir; model kareyi görünce "sarsıntı yeterince sert mi?"
diye kendisi değerlendirip parametreyi düzeltebilir — yani döngü insan olmadan kapanır. stdout'u yalnız protokole ayırmak da bir ders: tek bir başıboş yazı tüm konuşmayı bozar.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay. Resmî SDK (ModelContextProtocol.Core 2.3.0) net48'de çalışıyor; Unsafe binding redirect elle (App.config) → CLAUDE.md tuzaklarına eklenecek. stdout koruması (SetStdHandle), sıralı kilit, tam yol şartı, atomik apply. McpSandbox 62/62. Açık: gerçek Claude Code'da `claude mcp add` ile elle denenmedi → sağlamlaştırmada öğrenciyle; README'ye docs\MCP.md bağlantısı (BM).
