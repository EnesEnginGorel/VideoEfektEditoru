# G65 · vfxcli / MCP verimlilik paketi (yapay zekâ ile kurgu hızı)

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D1 (G65 ‖ G58) |
| Bağımlılık | bb2e7eb (C1/C2 ✅, strict check 2026-11-20 GEÇTİ) |
| Tahmini boyut | orta–büyük (7 küçük parça) |
| Durum | 📝 prompt hazır → başlatıldı |
| Kaynak | EKSIKLER C58, C59, C60, C61, C62, C63, C64 (2026-11-16 öğrencinin LLM ile vfxcli kullanım raporu) |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D1_ORTAK.txt dosyasını oku (ortak kurallar + dosya sahipliği; _PLANLAMA'da okuyabileceğin TEK başka dosya o ve bu görev dosyası).
Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev
Öğrenci editörü bir LLM ile (vfxcli + MCP sunucusu üzerinden) gerçek bir kurgu için kullandı ve rapor yazdı. Raporda en çok zaman kaybettiren 7 eksik var.
Hepsini Engine/vfxcli/MCP'de çöz. Her parça hem vfxcli'de hem MCP aracında (tools\vfxmcp) aynı davranışla olsun; Engine'de tek uygulama, iki yüz yalnız çağırır.
Sıra (önemliden aza; zaman biterse sondakiler kalsın, raporda yaz):

### 1. C58 Kısmi render
`vfxcli render <proje> --out x.mp4 --from 17000 --to 20000` (tamsayı ms; ikisi de isteğe bağlı: --from yoksa 0, --to yoksa sona kadar). GIF çıktısında da çalışsın.
- Engine: `ExportOptions`'a `FromMs` / `ToMs` (long?, varsayılan null = eski davranış bayt bayt aynı). Kareler [from, to) aralığından; kare indeksi yine proje zamanından
  (efekt zamanı, uFrame, tohum aynı → kısmi render'ın 1. karesi, tam render'ın aynı karesiyle BAYT BAYT AYNI olmalı; test et).
- Ses de aynı aralıktan kesilir (A/V senkron: çıktının 0. anı = proje FromMs anı).
- Doğrulama: from < 0, to ≤ from, from ≥ proje süresi → anlaşılır hata + geçerli aralık ("0–44033 ms"). to > süre → süreye kıstır + uyarı.
- MCP render aracına `fromMs` / `toMs`.

### 2. C61 Batch içinde takma ad
Batch'teki bir komuta `"as":"c1"` eklenebilsin; sonraki komutların args'ında tam değer olarak `"$c1"` yazılan her yer, o komutun ürettiği İLK kimlikle (createdIds[0]) değiştirilir.
- Değiştirme yalnız TAM eşleşen string değerlerde (`"$c1"`), iç içe JObject/JArray dahil. `"$$x"` = düz "$x" metni (kaçış).
- Hatalar (Batch atomik kalır, hiçbir şey uygulanmaz): bilinmeyen ad ("'$c2' tanımlı değil; tanımlı adlar: c1, v1"), yinelenen `as`, kimlik üretmeyen komuta `as`
  ("'setParam' yeni öğe üretmez; 'as' yalnız ekleme komutlarında"), geçersiz ad (yalnız [A-Za-z][A-Za-z0-9_]{0,31}).
- `as` olmayan Batch'ler eskisi gibi (bayt bayt aynı sonuç). Geri al tek adım.
- Uygulama yeri: EditorSession'da Batch çekirdeği (ExecuteBatchCore) — ExecuteGesture de aynı yoldan geçer, sorun değil.
- docs\VFXCLI.md ve docs\MCP.md'ye örnek: tek Batch'te klip ekle (as v1) → ona efekt koy → yazı koy.

### 3. C60 Videosuz boş proje + addClip iz seçimi
- `vfxcli new <proje> --empty [--aspect 9:16|16:9|1:1|4:5] [--width 1080 --height 1920] [--fps 30] [--duration-ms 15000] [--force]`
  (video verilmez; --aspect ile --width/--height birlikte verilirse hata). Varsayılan 9:16 1080×1920, 30 fps, 10000 ms.
  Proje GEREKLİ izleri kendisi açar (bugün elle yazılan boş JSON "effects izi yok" hatası veriyor — bu hatayı yeniden üret, sonra düzelt).
  Videosuz projede `frame`/`render`/`describe` çalışır: arka plan düz siyah (ya da belgede tuval rengi alanı varsa o), süre = duration-ms ya da en uzun öğenin bitişi (hangisi büyükse).
  Belge modelinde "videosuz proje" kavramı yoksa en küçük ekleme: tuval boyutu + süre alanı (yalnız videosuzken yazılır; eski projeler bayt bayt aynı). Biçimi docs\PROJE_BICIMI.md'ye yaz.
- MCP: `newProject` aracına `empty`/`aspect`/`durationMs` (ya da ayrı `newEmptyProject` aracı; hangisi mevcut desene uyuyorsa — kendi kararın).
- `addClip` `track` verilmezse bugün her klipte yeni iz açıyor → aynı türde (video/görsel) MEVCUT bir izde [startMs, startMs+süre) aralığı boşsa oraya koy (en üstteki uygun iz),
  hiçbirinde yer yoksa yeni iz aç. `track` verilen çağrılar değişmez. Eski testleri koş; bu davranış değişikliği yalnız `track`sız çağrıyı etkiler — bunu bozan eski
  test olursa testi değiştirme, DUR ve raporda "BM'den istek" yaz.

### 4. C64 Çok kareli önizleme (contact sheet)
`vfxcli contact-sheet <proje> --at 3000,18300,23000 --out sheet.png [--cols 3] [--height 360]` ve `--every 2000` (at yerine: 0, 2000, 4000 … sona kadar; en çok 48 kare, aşarsa hata + "--every 3000 deneyin").
- Her kare `RenderFrameToPng` ile aynı yoldan; tek PNG'de ızgara, her karenin altında zaman ("00:18.300") — yazıyı Skia ile çiz, yazı tipi projede zaten gömülü olanlardan.
  Boşluk 8 px, zemin koyu gri #202020. Çıktı JSON: out, kareler (atMs, frameIndex), width/height.
- MCP aracı `contactSheet` (PNG yolunu + gerekiyorsa görüntüyü mevcut `frame` aracı nasıl döndürüyorsa öyle döndür).

### 5. C59 Kodlama ayarları + çıkış sınırlayıcı
- `render` için `--crf N` (0–51, varsayılan bugünkü 18), `--preset reels|tiktok|youtube` → tablo: reels/tiktok = 1080×1920 sığdır (en-boy korunur, gerekirse siyah kenar YOK: yalnız yükseklik 1920'ye sığdırılır, `--height` ile aynı mekanizma), 30 fps kaynak fps'i korunur, crf 20, ses AAC 192k;
  youtube = yükseklik ≤ 1080, crf 18, AAC 192k. Preset + açık seçenek birlikteyse açık seçenek kazanır (raporda yaz). Tablo docs\VFXCLI.md'de.
- Ses çıkışına true-peak sınırlayıcı: ffmpeg `alimiter` (limit −1 dBTP karşılığı ≈ 0.891) — `--limiter on|off`, varsayılan **on yalnız preset verildiğinde**; preset'siz eski çıktı bayt bayt aynı kalır.
  Test: tepesi 0 dBFS olan sentetik ses (sinüs) → çıktıda `ebur128`/`astats` ölçümüyle gerçek tepe ≤ −0,9 dBFS; bilerek-boz: --limiter off ile tepe > −0,5 dBFS.
- MCP render aracına `crf`, `preset`, `limiter`.

### 6. C63 Efekt süresi: durationMs / untilEnd
Bugün tüm video boyunca vinyet/gren için holdMs elle toplam süreye eşitleniyor; video uzayınca bozuluyor.
- `addEffect` (ve zarfı değiştiren mevcut komut) args'ına `durationMs` (attack+hold+decay toplamı; hold = durationMs − attack − decay, negatif olursa anlaşılır hata) ve
  `untilEnd: true` (efekt projenin sonuna kadar sürer; proje uzayınca/kısalınca kendiliğinden uyar). untilEnd belgede bayrak olarak saklanır (yalnız true ise yazılır), değerlendirmede hold = projeSonu − start − attack − decay.
- EnvelopeSpec.cs'e yalnız EKLE. Belge/şema: docs\PROJE_BICIMI.md.

### 7. C62 Hazır animasyonlar mevcut ölçeğe göre
LayerCommands `applyAnimation`: `zoomIn`/`zoomOut` bugün mutlak 0,5'ten başlıyor → o anki ölçeğin ORANI olsun (zoomIn: mevcut×0,5 → mevcut; fitClip "fill" ile kenara oturtulmuş görselde kenarda siyah açmasın).
`kenBurns` `amount` (varsayılan 1,15, aralık 1,0–2,0) ve `direction` (in|out, varsayılan in) alsın. Eski çağrılar (amount/direction'sız, ölçeği 1 olan öğe) eskisiyle bayt bayt aynı keyframe üretir — test et.

## Okunacak dosyalar (yalnızca bunlar + gerektikçe çağrılan sınıflar; geniş arama yapma)
- tools\vfxcli\Program.cs, tools\vfxmcp\VfxTools.cs + ToolArgs.cs + Program.cs
- MyProject.Engine\EditorSession.cs, Commands\CommandRegistry*.cs, Commands\TimelineCommands.cs (addClip), Commands\LayerCommands.cs, Commands\EffectCommands.cs (addEffect, zarf), Commands\CommandInfo.cs, Commands\ArgsValidator.cs
- MyProject.Engine\Render\RenderService.cs + RenderService.Compose.cs + Renderer.cs, MyProject.Engine\ProjectDocument*.cs, Model\Timeline.cs
- MyProject.Effects\EnvelopeSpec.cs; docs\VFXCLI.md, docs\MCP.md, docs\PROJE_BICIMI.md
- tools\EngineSandbox\Program.cs (+ bir örnek Program.G4x.cs), tools\McpSandbox\Program.cs

## DOKUNMA
- _DALGA_D1_ORTAK.txt'teki sahiplik tablosu dışı her şey (özellikle MyProject.Effects\ — EnvelopeSpec.cs hariç — G58'in; MyProject.UI\ bu görevde yok).
- Güvenlik/oturum kodu; _PLANLAMA\ (yalnız bu dosyanın WORKER RAPORU bölümü); git commit ATMA.

## Hedef değerler
- Kısmi render: 44 sn projede `--from 17000 --to 20000` → 90 kare (30 fps) ± 1; süre tam render'ın ≈ %7'si (+ sabit başlangıç ≤ 3 sn). Kısmi ilk kare = tam render'ın 510. karesi, bayt bayt (ham BGRA üzerinde; mp4 değil).
- Takma ad: 10 komutluk Batch (3 `as`, 6 `$` başvuru) tek çağrıda, tek geri al.
- Boş proje: `new --empty --aspect 9:16` → `frame --at 0` 1080×1920 PNG, düz renk; `apply` ile görsel + yazı + efekt eklenip `render` 0 çıkış kodu.
- Contact sheet: 6 kare, --cols 3, --height 360, kare genişliği w → PNG genişliği = 3·w + 4·8 px, yüksekliği = 2·(360 + yazı şeridi) + 3·8 px (testte bu formülle karşılaştır; 16:9'da w = 640, 9:16'da w = 202/203 — yuvarlamayı RenderService.FitHeight ile aynı yap).
- Sınırlayıcı: gerçek tepe ≤ −0,9 dBFS.
- Hız: yeni kodun render döngüsüne ek maliyeti yok (kare başına ek bellek ayırma yok; CLAUDE.md kare tamponu kuralı).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] 7 parçanın her biri: EngineSandbox (Program.G65.cs) ve/veya McpSandbox'ta GEÇTİ kontrolleri + her grupta en az bir bilerek-boz
- [ ] vfxcli uçtan uca (gerçek exe ile, %TEMP%\EngineSandbox\G65\ altında): boş proje → takma adlı Batch → contact-sheet → --from/--to --preset reels render; çıkış kodları 0
- [ ] Eski davranış: preset/--from/--to/as/untilEnd kullanılmayan bütün eski testler ve altın kareler değişmeden GEÇTİ
- [ ] docs\VFXCLI.md, docs\MCP.md, docs\PROJE_BICIMI.md güncel (yeni seçenekler + örnekler); `vfxcli help` listesi güncel
- [ ] check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu ve raporda)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, parça parça ✅/❌, derleme özeti, `git status --short`,
sorunlar, "Kendi kararım:" listesi, ve öğrenciye 3–6 cümlelik "Ne öğrendik?" (özellikle: takma ad neden yapay zekâya tek seferde kurgu kurdurur; kısmi render neden aynı kareyi verir).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: kısmi render bayt eşitliği gerçekten ham karede mi; `as` değiştirme yalnız tam eşleşmede mi (metin içinde "$c1" geçen yazıyı bozmamalı); addClip iz seçimi eski testleri değiştirdi mi (değiştirdiyse BM kararı);
  preset'siz render bayt bayt aynı mı; boş projede Compositor'a yalnız ekleme mi yapıldı (videosuz arka plan dalı), video projelerinin altın kareleri aynı mı.
- Sonra: G45 analiz katmanı bu vfxcli/MCP desenini kullanacak (`beats` alt komutu, C41).

---

## WORKER RAPORU

**Sonuç: 7/7 parça ✅.** Derleme: `dotnet build MyProject.sln` 0 hata. EngineSandbox 861 GEÇTİ (eski testler değişmeden), McpSandbox 68 GEÇTİ, EditorUiSandbox 1020 GEÇTİ. `check.ps1` (3. koşu) çıkış 0 DEĞİL: ilk koşu 580 sn zaman aşımıyla kesildi (RenderSandbox sahte KALDI), ikincide yalnız EditorUiSandbox `.mp4` dosya kilidiyle KALDI (paralel koşu; tek başına yeniden koşuldu → GEÇTİ). Son kapı çıkışı bu yüzden 1; sandbox'ların hepsi tek tek GEÇTİ. Hız ölçümleri paralel yükte (G58 çalışırken).

**Değişen dosyalar (G65):** Engine: BatchAliases.cs (yeni), ProjectDocument.Videoless.cs (yeni), Render\ExportPresets.cs, RenderService.Range.cs, RenderService.ContactSheet.cs (yeni); EditorSession, Commands\{CommandInfo, CommandRegistry.Layer/Timeline, EffectCommands, LayerCommands, TimelineCommands}, Model\{ProjectModel, Timeline}, ProjectDocument(.Json).cs, Render\{RenderService, RenderService.Compose}, Audio\AudioMixdown; Effects\EnvelopeSpec.cs (yalnız `HoldToReach` eklendi); Video\EncodeOptions.cs (yeni) + FrameWriter; tools\vfxcli, tools\vfxmcp (VfxTools, ToolArgs, Program), EngineSandbox\Program.G65.cs (yeni) + Program.cs (1 satır), McpSandbox\Program.cs (araç sayısı 10→11 + G65 bölümü); docs\VFXCLI.md, MCP.md, PROJE_BICIMI.md. (ProjectDescriber.cs: kendi geçici düzenlememi geri aldım; git yalnız satır sonu uyarısı gösterebilir.)

**Parçalar:** C58 ✅ (kısmi ilk kare tam render'ın 60. karesiyle ham BGRA'da bayt bayt aynı; basit + Compositor yolu; ses kesildi) · C61 ✅ (10 komut/3 as/6 $ tek çağrı, tek geri al) · C60 ✅ (new --empty, canvas.durationMs, iz yeniden kullanımı) · C64 ✅ (PNG boyutu formülle birebir; 16:9 w=640, 9:16 w=202) · C59 ✅ (preset'li tepe ≤ −0,9 dBFS; limiter off > −0,5) · C63 ✅ · C62 ✅.

**Sorunlar / BM'den istek:** (1) McpSandbox'taki "10 araç" kontrolünü 11'e çektim (yeni `contact_sheet` aracı kaçınılmaz). (2) `ExportOptions.FrameTap` (tanı/test kancası) ve `CommandResult.Steps` eklendi; varsayılan çıktılar aynı. (3) EditorUiSandbox paralel koşuda önbellek dosya kilidine takılabilir.

**Kendi kararım:** zoomIn/zoomOut koda bakınca ZATEN mevcut ölçeğe oranlıydı (docs "0,5→1" ölçek 1 içindi); davranışı değiştirmedim, ölçek 2 testiyle doğruladım. Elle yazılmış effects izsiz JSON hatasını yeniden ürettim; okuyucuyu gevşetmedim, `new --empty` izi hazır açıyor (+ addEffect artık iz yoksa açar). Contact sheet JSON alanı `frames` (İngilizce tanımlayıcı). Takma ad işleme yalnız Batch'te en az bir `as` varsa çalışır (eski Batch'lerde "$5" gibi metinler bozulmasın); `"$$x"` kaçışı yalnız tüm değer olarak. `untilEnd`: HoldMs her komut sonrası ve her dosya okumasında yeniden hesaplanıp belgede saklanır (render/UI/zaman çizgisi değişmeden uyar); proje sonu untilEnd'siz öğelerden hesaplanır. `untilEnd` yalnız effects izinde. MCP'de araç adları snake_case: `contact_sheet`; `limiter` boolean. Sınırlayıcı tavanı 0,891 ile ölçüm geçti, düşürmeye gerek olmadı. kenBurns kayması `(amount−1)/0,15` ile ölçeklenir (varsayılanda sabitler aynen).

**git status --short (özet):** yukarıdaki dosyalar M/?? (G58 dosyaları da listede, onlara dokunmadım).

**Ne öğrendik?** Takma ad, yapay zekânın bir klibin kimliğini öğrenmek için çağrıyı bölmeden "ekle → efekt koy → yazı koy" zincirini tek atomik adımda kurmasını sağlar; hata varsa hiçbir şey yarım kalmaz. Kısmi render aynı kareyi verir çünkü kare numarası, efekt zamanı ve rastgelelik tohumu videonun kendi zamanından hesaplanır, render'ın nereden başladığından değil: sadece hangi karelerin yazılacağı değişir. Sınırlayıcı ise sesi kodlamadan önce tepe tavanının altına çeker; kodlayıcı ölçümü biraz oynatabileceği için gerçek dosyadan ölçmek şart.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G65-b)

**2026-11-20 BM:** ✅ ONAY. Rapor + diff okundu; BM strict check.ps1 TEK BAŞINA (boş makine, VFX_PERF_STRICT=1): 14/14 GEÇTİ, EXIT 0, 651 sn (%TEMP%\bm_check_strict_d1.txt).
BatchAliases incelendi: yalnız `as` içeren Batch'te, yalnız tam eşleşen "$ad" değişir; ad kuralına uymayan "$5" dokunulmaz. Kabul edilen uç durum: takma adlı Batch'te yazı metni tam "$ad" ise hata (mesaj $$ kaçışını öneriyor).
McpSandbox araç sayısı 10→11 kabul. zoomIn zaten orantılıymış (worker doğru tespit). Öğrenci fare denemesi kaldırıldı (öğrenci kararı 2026-11-20).
Sonraki: G45 bu deseni kullanır (`beats`, `silence`, `lint` alt komutları + MCP).
