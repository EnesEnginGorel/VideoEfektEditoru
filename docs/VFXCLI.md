# vfxcli — komut satırı yüzü

Proje belgesini ve görüntü üretimini komut satırından yönetir; formla aynı `EditorSession` komutlarını ve aynı `Renderer`'ı kullanır
(önizleme ile çıktı aynı koddan geçer). İnsan ve yapay zekâ aynı komutları kullanır. Exe: `tools\vfxcli\bin\Debug\net48\vfxcli.exe`.

## Alt komutlar
| Komut | Ne yapar |
|---|---|
| `vfxcli commands` | Proje komutları (ad, açıklama, argüman şeması) — JSON dizi |
| `vfxcli catalog` | Efektler ve parametre aralıkları — JSON dizi (`--transitions`: `{effects, transitions}`; G53: klip arası geçişler ayrı listede) |
| `vfxcli catalog --generators` | (G59) Aynı katalog + üretici katmanlar: `{effects, generators}` (`--transitions` ile birlikte: üç liste). Bayraksız `catalog` çıktısı değişmedi |
| `vfxcli describe-effect <kod>` | (G59) Tek tanım: efekt (`shake`, `user/<kod>`), geçiş ya da üretici (`gradient`) — parametreler, aralıklar, tutamaklar, hızlı stiller (JSON). Yanlış kodda en yakın ad önerilir (çıkış 1) |
| `vfxcli text-styles` | Hazır yazı stilleri (`[{name, description, style}]`), yazı tipleri ve `style` alan adları — JSON (`listTextStyles` sorgusu; `applyTextStyle` adları). Yazı komutları (`setTextStyle`, `applyTextStyle`, `splitWords`, `setWord`, `importSrt`) `vfxcli commands` listesindedir |
| `vfxcli curves` | Eğri adları (zarf `attackCurve` / `curve` / `holdCurve` ve keyframe `ease`): `[{ "name", "family", "kind", "description" }]` — JSON dizi; son satır özel `cubic-bezier(x1, y1, x2, y2)` yazımı (`listCurves` sorgusu) |
| `vfxcli check-effect <dosya.sksl>` | Yazdığın efekti ayrıştırır, derler, ne kadar ağır olduğunu ölçer (Shader editöründeki Derle ile aynı kod); JSON |
| `vfxcli import <video>` | Videoyu çalışma kopyasına çevirir (önbellekli); `{"workingCopyPath",...}` |
| `vfxcli new <proje.vfxproj> <video> [--force]` | import + boş proje + `setMedia`; dosya varsa `--force` ister |
| `vfxcli apply <proje> <komut.json\|-> [--dry-run]` | Komut ya da komut DİZİSİ (atomik) uygular, kaydeder; `-` = stdin (UTF-8) |
| `vfxcli describe <proje>` | Projenin metin özeti (JSON değil) |
| `vfxcli frame <proje> --at <ms> --out <png> [--height N]` | Tek kareyi efektlerle PNG yazar |
| `vfxcli render <proje> --out <mp4> [--height N] [--no-audio]` | Tüm videoyu efektlerle mp4 yazar; ilerleme stderr'e `%37` |
| `vfxcli render <proje> --out <x.gif> [--fps 15] [--width 480] [--height N]` | Uzantı `.gif` ise: önce %TEMP%'e sessiz mp4, sonra iki geçişli paletle GIF (geçici mp4 silinir). `--fps` 5–30, `--width` 120–1080 |
| `vfxcli scenes <video\|proje.vfxproj> [--threshold 0.4] [--json]` | Sahne kesmelerini bulur. `--json`: `[{"atMs":1000,"score":0.724}]` (`score` yoksa `null`); yoksa metin liste |
| `vfxcli scenes <proje> --add-markers [--label kesme]` | Her kesmeye `addMarker`; hepsi TEK Batch (atomik, tek geri alma adımı), proje atomik kaydedilir |
| `vfxcli scenes <proje> --place <efekt> [--offset-ms -40]` | Her kesmeye `addEffect` (tek Batch); başlangıç = kesme + offset (0'ın altı 0'a kıstırılır). `--add-markers` ile birlikte verilebilir |
| `vfxcli analyze <video\|proje> [--force]` | (G45) Sesi/görüntüyü bir kez analiz eder → `analysis.json` yolu + özet (BPM, güven, vuruş/sessizlik sayısı, LUFS, sahne kesmesi); önbellekli. Ayrıntı: [ANALIZ.md](ANALIZ.md) |
| `vfxcli beats <video\|proje> [--json] [--min-strength 0.3] [--accents-only] [--every 1\|2\|4] [--media md_2]` | (G45) Müziğin vuruşları: BPM, güven, `{atMs, strength, downbeat, accent}`; projede PROJE zamanında |
| `vfxcli beats <proje> --add-markers [--label vuruş]` · `--place <efekt> [--offset-ms -40] [--every 2\|4] [--min-confidence 0.3]` | (G45) Vuruşlara işaret / efekt (tek Batch, atomik, kaydeder; `scenes` ile aynı desen). Güven < eşik ise `LOW_CONFIDENCE` ile durur |
| `vfxcli structure <video\|proje> [--json] [--add-markers] [--media md_2]` | (G77) Müziğin yapısı: bölümler `{startMs,endMs,kind,energy}` (`intro`, `build`, `drop`, `break`, `outro`, `verse`) + drop anları `{atMs,strength}`; projede PROJE zamanında. `--add-markers` (proje): bölüm başlarına ve drop'lara `giriş`/`yükseliş`/`drop`/`kırılma`/`çıkış` işareti, tek Batch (atomik, tek geri al), proje kaydedilir. `analyze` özetinde `sectionCount` + `firstDropMs`. Yöntem: [ANALIZ.md](ANALIZ.md) "Müzik yapısı" |
| `vfxcli silence <video\|proje> [--threshold-db -35] [--min-ms 400] [--json]` | (G45) Sessiz aralıklar `{startMs,endMs,durationMs}` — YALNIZ ÖNERİ, kesme uygulanmaz |
| `vfxcli loudness <video\|proje> [--media md_1]` | (G45) Entegre LUFS, LRA, gerçek tepe dBTP, 1 sn'lik seri, en yüksek an — JSON |
| `vfxcli lint <proje> [--fast] [--json]` | (G45) Proje denetimi; `error` varsa çıkış 1. `--fast` yalnız render'sız kontroller; yoksa ≤ 480p render + ilk/son kare, donmuş görüntü, çıktı sesi |
| `vfxcli moments <proje> [--count 6] [--sheet out.png] [--cols 3] [--height 360]` | (G45) En önemli N an (güçlü vuruş, sahne kesmesi, en yüksek ses, efekt başlangıcı) + isteğe bağlı contact sheet |
| `vfxcli keycolor <proje> --clip cl_1 [--at 1500]` | (G63) Klibin EFEKTSİZ karesinin kenar şeridinden zemin rengini tahmin eder (renk anahtarı için); JSON `{ok, clip, atMs, color, coverage, confidence, warning?}`. Projeyi DEĞİŞTİRMEZ |

Ortak seçenekler: `--effects-dir <klasör>` (klasördeki `*.sksl` dosyaları `user/<kod>` olur), `--cache-dir <klasör>` (çalışma kopyaları; import/new).

## Çıkış kodları ve çıktı
- `0` başarı · `1` komut/doğrulama hatası · `2` kullanım hatası (yanlış alt komut/seçenek; "bunu mu demek istediniz" ipucu verir).
- stdout makine çıktısıdır (JSON); ilerleme ve uyarılar stderr'e gider. `render` sırasında Ctrl+C iptal eder: yarım dosya silinir, çıkış 1, kod `CANCELLED`.
- Hata biçimi: `{"ok":false,"errors":[{"code":"UNKNOWN_EFFECT","message":"...","hint":"bunu mu demek istediniz: 'shake'?","path":"batch[0].args.effect"}]}`.
  `code` sabittir (makine karar verir), `message` insan içindir, `path` hatalı yeri gösterir.
- G67: `frame` (ve MCP `render_frame`) hazırlık uyarılarını da `warnings`'e koyar (örn. `MODULATOR_NO_ANALYSIS`: modülatör analiz bulamadı, sinyal 0; `render` ile aynı kod ve ipucu).
- Projedeki efektlerden biri bozuksa `frame` yine de çizer ve uyarıyı `warnings`'e yazar; `render` ise HİÇ başlamaz (bozuk efekt sessizce eksik kalmasın).

## Örnek oturum
```
vfxcli new proje.vfxproj klip.mp4
echo [{"command":"addEffect","args":{"effect":"shake","startMs":1000}},{"command":"addEffect","args":{"effect":"flash","startMs":1000}}] | vfxcli apply proje.vfxproj -
vfxcli describe proje.vfxproj
vfxcli frame proje.vfxproj --at 1033 --out kare.png
vfxcli render proje.vfxproj --out cikti.mp4 --height 360
```
Zaman çizgisi (G43): `removeTrack` (`{"id":"trk_a2"}`, yalnız boş iz) ve `moveKeyframe` (`{"id":"cl_2","fromMs":600,"toMs":800}`; `path` yoksa o andaki bütün yollar). Arayüzdeki her kes/kırp/taşı hareketi bu komutların tek Batch'idir: baş kırpma = `trimClip inMs` + `moveClip startMs` (uzatırken önce `moveClip`, kısaltırken önce `trimClip`: yoksa komşuya biner).
G43-b: baş kırpmada `trimClip` `{"keepContentAnimation":true}` alır (arayüz hep gönderir): klibin keyframe'leri ve klip içi efektleri içerikle birlikte kalır; varsayılan `false` eski davranıştır. Dalgalı sil = `removeItem` + sağdakilere `moveClip`/`setItem startMs` (tek Batch); Sesi ayır = `addTrack audio` (boş ses izi yoksa) + `addClip` + `setClip volume 0` (tek Batch).

İz kilidi/gizleme (G43-c): `{"command":"setTrack","args":{"id":"trk_v1","locked":true}}` — kilitli izdeki öğeyi değiştiren komutlar `TRACK_LOCKED` verir (ipucunda kilidi açan komut); `"hidden":true` (ses izi hariç) izi önizlemede ve dışa aktarmada çizmez, sesini etkilemez. İkisi de yalnız true iken belgeye yazılır. Arayüzde: Böl ▾ / Sil ▾ menüleri (Solu sil/Sağı sil = `trimClip` + `moveClip`, Tüm izlerde böl = bütün klipler için `splitAt`, Boşluğu kapat = sağdakilere `moveClip`), ◆ Keyframe (`setKeyframe`/`removeKeyframe` tek Batch), Kes/Kopyala/Yapıştır (`addClip`+`setClip`+`setTransform`+`setMask`+`setKeyframe`+`addEffect clip` tek Batch).
Ses ayarı (G42): `{"command":"setTrack","args":{"id":"trk_a1","volume":0.6,"muted":false,"solo":true}}` — iz düzeyi (0–2), sessiz, solo; `vfxcli render` çok klipli projede sesi karıştırıcıyla yazar.
Hızlı stil ve zar (G57-A): `{"command":"applyStyle","args":{"id":"fx_3","style":"Altın yağmur"}}` — efektin hazır stilini uygular (stil adları `vfxcli catalog` çıktısında efektin `styles` alanındadır; adı yanlışsa geçerli stiller + "bunu mu demek istediniz" döner);
`{"command":"randomizeParams","args":{"id":"fx_3","seed":12}}` — 🎲 Zar: `@dice`'lı parametrelere ve efekt tohumuna aynı tohumda aynı değerleri verir (`seed` verilmezse belgeden türetilir). İkisi de tek geri al adımıdır. Seçim parametreleri sayıyla ya da adla verilir: `"kind":"Konfeti"`.

Saat 1033 ms 30 fps'te 31. karedir (zaman kare numarasından hesaplanır). Komut ve efekt listesi için `vfxcli commands` / `vfxcli catalog`.

## Proje dosyası = API
`.vfxproj` düz JSON'dur (biçim: `schemaVersion`, `media`, `tracks`, `markers`); vfxcli, LLM ve editör aynı dosyayı aynı `EditorSession` komutlarıyla değiştirir.
- `media.path`: çalışma kopyası (önbellekteki temiz mp4; render ve önizleme bunu okur).
- `media.sourcePath`: kullanıcının açtığı ORİJİNAL video (`vfxcli new` tam yolunu yazar). Çalışma kopyası silinirse (önbellek temizlendi, başka makine)
  editör videoyu buradan yeniden içe aktarır.
- Editör açıkken `.vfxproj` dışarıdan değişirse (`vfxcli apply`, `vfxcli scenes --place`, bir LLM) editör dosyayı canlı yükler; bu değişiklik editörde
  tek bir adımdır, Ctrl+Z ile geri alınır.

## Sahne kesmeleri: "klipteki her kesmeye flash koy"
```
vfxcli new proje.vfxproj klip.mp4
vfxcli scenes proje.vfxproj --json                      # önce bak: [{"atMs":1000,"score":0.724},{"atMs":2000,"score":0.527}]
vfxcli scenes proje.vfxproj --add-markers --place flash # 2 işaret + 2 flash (960 ve 1960 ms), tek adım, kaydedildi
vfxcli describe proje.vfxproj
vfxcli render proje.vfxproj --out paylas.gif --fps 15 --width 480
```
- **`score` nedir:** ffmpeg'in `scene` ölçüsü: bir kare ile öncekinin piksel farkı (0 = aynı, 1 = bambaşka). Eşiği aşan kare kesme sayılır.
  Varsayılan 0.4 sert kurgu kesmelerini yakalar, kamera hareketini saymaz; yumuşak geçişler (fade) için 0.2–0.3 dene. Eşik 0.05–0.95 dışıysa çıkış 2.
- 300 ms'den yakın iki kesme birleştirilir (ilki kalır): flaş patlaması ya da hızlı geçiş iki darbe olmasın.
- `--offset-ms -40`: darbe efektinin tepesi (atak) kesme karesine denk gelsin diye efekt 40 ms önce başlar.
- Çıktı (`--add-markers`/`--place`): `apply` ile aynı `{"ok","revision","createdIds","warnings","errors"}` + `cuts` (bulunan kesmeler) + `commands`
  (uygulanan Batch; aynısı `apply` ile tekrar verilebilir). Biri hatalıysa (ör. `--place flsh` → `UNKNOWN_EFFECT`, hint `'flash'`) hiçbiri eklenmez, proje değişmez, çıkış 1.
  Kesme yoksa proje değişmez, çıkış 0, `warnings`'te öneri.
- Hız: 60 sn 1080p video ~1 sn (kareler taramadan önce 320 piksel genişliğe küçültülür). Ctrl+C iptal eder (`CANCELLED`).

## Kendi efektini denemek
Efekt biçimi: [EFEKT_YAZMA.md](EFEKT_YAZMA.md). Dosyayı bir klasöre koy ve `--effects-dir` ile ver:
```
vfxcli catalog --effects-dir efektlerim            # "user/benim_efektim" listede görünmeli
vfxcli apply proje.vfxproj komut.json --effects-dir efektlerim   # {"command":"addEffect","args":{"effect":"user/benim_efektim","startMs":500}}
vfxcli frame proje.vfxproj --at 600 --out k.png --effects-dir efektlerim
```
Derlenmeyen efekt `COMPILE_ERROR` verir; mesajdaki satır numarası KENDİ dosyanın satırıdır.

### Efekti yazarken kontrol et: `check-effect`
```
vfxcli check-effect efektlerim\benim_efektim.sksl
```
Geçerliyse çıkış 0 ve `{"ok":true,"code":"benim_efektim","name":...,"params":[...],"estimate1080pMs":85.2,"estimate480pMs":17.0,"weight":"orta","weightText":"...","passCount":1}`. `passCount` (G67): efektin geçiş sayısı (tek geçişli = 1; çok geçişli glow/lightrays/gaussblur gibi efektlerde 2+).
Hatalıysa çıkış 1 ve `{"ok":false,"errors":[{"code":"COMPILE_ERROR","line":12,"message":"...","hint":"docs\\EFEKT_YAZMA.md §9"}]}`;
`code` `COMPILE_ERROR` (SkSL derlenmedi) ya da `INVALID_EFFECT_FILE` (üst bilgi/parametre hatası) olur, `line` KENDİ dosyanın satırıdır (0 = satıra bağlanamadı).
Dosya yoksa çıkış 2. `weight`: hafif (≤ 40 ms/kare, 1080p) · orta (≤ 120) · ağır · çok ağır.

Katman komutları (G57-B): `{"command":"fitClip","args":{"id":"cl_1","mode":"fill"}}` (tuvali doldur) · `{"command":"applyAnimation","args":{"id":"cl_1","preset":"fade","kind":"in","durationMs":500}}` (hazır giriş/çıkış, `kenBurns`) · karışım modu: `setClip`/`setText`/`setItem` içinde `"blend":"multiply"` (`normal, screen, add, multiply, overlay, softlight, darken, lighten`).

## G65: yapay zekâ ile hızlı kurgu paketi

### Kısmi render: `--from` / `--to` (C58)
```
vfxcli render proje.vfxproj --out parca.mp4 --from 17000 --to 20000     # yalnız [17000, 20000) ms → 90 kare @30 fps
vfxcli render proje.vfxproj --out parca.gif --from 1000 --to 2000       # GIF'te de çalışır
```
Tamsayı ms; ikisi de isteğe bağlı (`--from` yoksa 0, `--to` yoksa sona kadar). Kare numarası, efekt zamanı ve rastgelelik tohumu PROJE zamanından sürer:
kısmi render'ın ilk karesi, tam render'ın aynı numaralı karesiyle **bayt bayt aynıdır** (ham kare; mp4 sıkıştırması farklı olabilir). Ses de aynı aralıktan kesilir
(çıktının 0. anı = ilk karenin anı). Hatalar: `from < 0`, `to ≤ from`, `from ≥ süre` → `OUT_OF_RANGE` + geçerli aralık (`0–44033 ms`); `to > süre` → süreye kıstırılır + `RANGE_CLAMPED` uyarısı.

### Batch içinde takma ad: `"as"` ve `"$ad"` (C61)
Bir ekleme komutuna `"as":"v1"` yaz; sonraki komutların args'ında TAM DEĞER olan `"$v1"` o komutun ürettiği İLK kimlikle (`createdIds[0]`) değişir.
```json
[{"command":"addMedia","as":"m","args":{"path":"C:\foto.png","kind":"image","width":1080,"height":1920}},
 {"command":"addClip","as":"v1","args":{"media":"$m","startMs":0,"durationMs":5000}},
 {"command":"fitClip","args":{"id":"$v1","mode":"fill"}},
 {"command":"addEffect","args":{"effect":"shake","startMs":0,"clip":"$v1"}},
 {"command":"addText","args":{"text":"Merhaba","startMs":500,"durationMs":3000}}]
```
Kurallar: yalnız tam eşleşen metin değerleri değişir (iç içe nesne/dizi dahil); `"$$x"` = düz `"$x"` metni; `"$5"` gibi ad kuralına uymayan metin takma ad sayılmaz.
Ad: `[A-Za-z][A-Za-z0-9_]{0,31}`. Hatalar (Batch atomik, hiçbir şey uygulanmaz): tanımsız ad (`'$c2' tanımlı değil; tanımlı adlar: c1, v1`), yinelenen `as`,
kimlik üretmeyen komuta `as`, geçersiz ad. Batch'te hiç `as` yoksa değerler işlenmez (eski Batch'ler aynı). Sonuçta `aliases` ({"v1":"cl_1"}); tek geri al adımı.

### Videosuz boş proje (C60)
```
vfxcli new proje.vfxproj --empty [--aspect 9:16|16:9|1:1|4:5] [--width 1080 --height 1920] [--fps 30] [--duration-ms 10000] [--force]
```
Video verilmez; `--aspect` ile `--width/--height` birlikte verilmez. Varsayılan 9:16 (1080×1920), 30 fps, 10000 ms. Gerekli `effects` izi hazır gelir.
`frame`/`render`/`describe` çalışır; arka plan tuval rengi (`setCanvas background`, varsayılan siyah); süre = `--duration-ms` ya da en geç biten öğe (hangisi büyükse).
`addClip` `track` verilmezse aynı türde aralığı boş MEVCUT iz (en üstteki) kullanılır, yoksa yeni iz açılır.

### Çok kareli önizleme: `contact-sheet` (C64)
```
vfxcli contact-sheet proje.vfxproj --at 3000,18300,23000 --out sheet.png [--cols 3] [--height 360]
vfxcli contact-sheet proje.vfxproj --every 2000 --out sheet.png      # 0, 2000, 4000 … sona kadar (en çok 48 kare)
```
Her kare `frame` ile aynı yoldan çizilir; altında zaman (`00:18.300`). Boşluk 8 px, zemin `#202020`, şerit 28 px. PNG genişliği = cols·w + (cols+1)·8; yüksekliği = rows·(h+28) + (rows+1)·8.
48'den fazla kare → hata + `--every N deneyin`. Çıktı: `{ok,out,frames:[{atMs,frameIndex}],width,height,frameWidth,frameHeight,cols,rows}`.

### Kodlama ayarları: `--crf`, `--preset`, `--limiter` (C59)
`vfxcli render proje.vfxproj --out x.mp4 [--crf 0-51] [--preset reels|tiktok|shorts|youtube] [--limiter on|off]`

| preset | yükseklik | crf | ses | sınırlayıcı |
|---|---|---|---|---|
| `reels`, `tiktok`, `shorts` | ≤ 1920 (oran korunur, büyütmez, siyah kenar yok; `--height` ile aynı mekanizma) | 20 | AAC 192k | on |
| `youtube` | ≤ 1080 | 18 | AAC 192k | on |

Kare hızı kaynağınki kalır. Açık seçenek (`--crf`, `--height`, `--limiter`) preset'i ezer (stderr'e not düşer). Preset YOKSA hiçbir şey değişmez (crf 18, sınırlayıcı kapalı, eski çıktı bayt bayt aynı).
`--limiter on`: ffmpeg `alimiter` (tavan ≈ 0,891 = −1 dBFS); preset verilince varsayılan on.

### Efekt süresi: `durationMs` / `untilEnd` (C63)
`addEffect`/`setItem` args'ında: `"durationMs":2000` (attack+hold+decay toplamı; hold = durationMs − attack − decay, negatif olursa hata) ya da `"untilEnd":true`
(efekt sona kadar sürer: effects izinde proje sonuna, klip efektinde klip sonuna kadar; uzayınca/kısalınca tutma kendiliğinden uyar; vinyet/gren, renk anahtarı için). İkisi (ve `envelope.holdMs`) birlikte verilmez.

### Hazır animasyonlar (C62)
`zoomIn`/`zoomOut` MEVCUT ölçeğin 0,5 katı ↔ mevcut ölçek arasında gider. `kenBurns` `"amount"` (1,0–2,0; varsayılan 1,15) ve `"direction"` (`in`|`out`) alır;
ölçek hiçbir an mevcut ölçeğin altına inmez (fitClip `fill` ile oturtulmuş görselde kenar siyah açılmaz).

## G59: üretici katman — videosuz motion grafik

**Üretici**, kaynağı video/foto değil FORMÜL olan klip: `gradient` Gradyan · `meshgrad` Akan gradyan · `pattern` Desen · `noise` Gürültü · `plasma` Plazma · `aurora` Kutup ışığı · `lensflare` Lens parlaması · `solid` Düz renk.
Parametre adları ve aralıkları: `vfxcli catalog --generators` ya da `vfxcli describe-effect pattern`.

Baştan sona örnek (hiç video yok):
```powershell
tools\vfxcli\bin\Debug\net48\vfxcli.exe new motion.vfxproj --empty --aspect 9:16 --duration-ms 5000
```
`motion.json` (tek Batch = tek geri al adımı):
```json
[
  { "command": "addGenerator", "as": "zemin", "args": { "generator": "gradient", "durationMs": 5000,
      "params": { "colorCount": "3 renk", "color1": "#2B1055", "color2": "#D53A7A", "color3": "#FFB15C", "angleDeg": 90 } } },
  { "command": "addGenerator", "args": { "generator": "lensflare", "durationMs": 5000, "params": { "sourceX": 0.25, "sourceY": 0.2 } } },
  { "command": "addText", "args": { "text": "Merhaba", "startMs": 0, "durationMs": 5000 } }
]
```
```powershell
tools\vfxcli\bin\Debug\net48\vfxcli.exe apply motion.vfxproj motion.json
```
```powershell
tools\vfxcli\bin\Debug\net48\vfxcli.exe render motion.vfxproj --out motion.mp4 --height 1280
```

- `addGenerator {generator, startMs?=0, durationMs?=5000, track?, params?, blend?, seed?}` → `createdIds` = `[cl_N, fx_N]` (klip + üretici öğesi). `track` verilmezse aralığı boş video izi, yoksa üstte yeni iz.
- Karışım verilmezse üreticinin kendi varsayılanı yazılır (`aurora`, `lensflare` = `screen`; ötekiler `normal`). Video üstüne ışık katmanı: yalnız `addGenerator lensflare` yeter.
- Üretici parametreleri `fx_N` kimliğiyle değişir: `setParam {"id":"fx_2","name":"size","value":1.4}`, `setKeyframe`, `setModulator`. Klibin kendisi (`cl_N`) sıradan kliptir: `moveClip`, `trimClip`, `splitAt`, `setTransform`, `setMask`, `setClip {blend}`, klip efekti (`addEffect {"clip":"cl_1",…}`), geçiş.
- `setGenerator {clip, generator}`: tür değişir; aynı adlı uyumlu ayarlar korunur, elle değiştirdiğin ama yeni türe uymayanlar uyarıda sayılır.
- `describe` satırı: `cl_1 · üretici Gradyan (Doğrusal) · 0.000–5.000 sn · fx_1 gradient …`. `lint`: `GENERATOR_HIDES_BELOW` (bilgi): opak üretici alttaki videoyu tamamen örtüyorsa "karışımı Ekran/Topla yapın ya da opaklığı düşürün".

## G68: klip zamanı — kare dondurma, ters oynatma, hız rampası (`apply` ile)

Ayrı alt komut yok; üç yetenek de proje komutudur. "2. saniyede 0,5 sn dondur, sonra ters oynat" (tek videolu projede klip `cl_1`; komut.json):
```
#   [{"command":"freezeFrame","args":{"id":"cl_1","atMs":2000,"durationMs":500}},
#    {"command":"setClip","args":{"id":"cl_2","reverse":true}}]
vfxcli apply proje.vfxproj komut.json
vfxcli contact-sheet proje.vfxproj --at 1500,2000,2400,2600,3500 --out kare.png
```
- `freezeFrame` sonrası `createdIds` = `[donmuş parça, sağ parça]`; tek klipli projede sağ parça `cl_2`, donmuş parça `cl_3` olur (yukarıdaki ikinci komut sağ parçayı ters oynatır).
- Hız rampası: `{"command":"applySpeedRamp","args":{"id":"cl_1","ramp":"slowFast"}}` (`slowFast`, `montage`, `hero`, `flashForward`, `slowStop`, `speedIn`, `none`; isteğe bağlı `fromMs`, `toMs`, `ripple`). Rampalı klipte ses çalınmaz.
- Ters klipte `frame`, `contact-sheet` ve `render` ters çalışma kopyasını gerekirse önce hazırlar (medyanın yanında `*.rev_*.mp4`; ikinci kez beklenmez). Ayrıntı: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G68".
- **G71:** `freezeFrame` ve `hitFrame` isteğe bağlı `"ripple":false` alır: donmuş parça klibin devamının üstüne yazar, proje uzamaz, müzik/yazı kaymaz. Ör. `{"command":"hitFrame","args":{"atMs":3200,"ripple":false}}`. Ayrıntı: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G71".

## G45: videoyu "duymak" — analiz katmanı (vuruş, sessizlik, ses yüksekliği, lint, moments)
Biçimler, algoritmalar ve sınırlar: [ANALIZ.md](ANALIZ.md). Hepsi aynı `analysis.json` önbelleğini kullanır (çalışma kopyasının yanında; ikinci çağrı ≤ 200 ms).
Girdi bir proje (`.vfxproj`; zamanlar PROJE zamanı) ya da tek video/ses dosyası (zamanlar kaynak zamanı) olabilir; video dosyası önce çalışma kopyasına çevrilir (`--cache-dir`).

### Uçtan uca: "müziğin her ikinci vuruşuna flaş"
```
vfxcli new proje.vfxproj klip.mp4
vfxcli analyze proje.vfxproj                                  # BPM 120.0, güven 0.98, 60 vuruş, LUFS, sessizlik … → klip.mp4.analysis.json
vfxcli beats proje.vfxproj --every 4                          # önce bak: ölçü başı vuruşlar (metin); --json makine biçimi
vfxcli beats proje.vfxproj --place flash --every 2            # her ikinci vuruşa flash, TEK atomik adım, kaydedildi (40 ms önce başlar)
vfxcli lint proje.vfxproj --fast                              # art arda efekt? saniyede > 3 flaş? boşluk? (render'sız, anında)
vfxcli moments proje.vfxproj --count 6 --sheet anlar.png      # nereye bakmalı: 6 an + tek PNG
vfxcli contact-sheet proje.vfxproj --every 2000 --out sheet.png
vfxcli lint proje.vfxproj                                     # render'lı: ilk kare siyah mı, donmuş görüntü, çıktı sesi (−14 LUFS)
```
- **`beats --json`:** `{"ok", "source":{"mediaId","path","bpm","confidence","lowConfidence"}, "timeBase":"project|source", "totalBeats", "count", "beats":[{"atMs","strength","downbeat","accent"}], "warnings"}`.
- **`--every N`:** ilk ölçü başından (downbeat) sayılır: 2 = her ikinci vuruş, 4 = yalnız ölçü başları. Önce `--every`, sonra `--min-strength` (0–1) ve `--accents-only` (en güçlü %10) uygulanır. `N` 1–16.
- **`--place`/`--add-markers`:** çıktı `apply` ile aynı (`ok, revision, createdIds, warnings, errors`) + `beats`, `source`, `commands` (uygulanan Batch). Bilinmeyen efekt (`--place flsh`) → `UNKNOWN_EFFECT`, hiçbir şey eklenmez, çıkış 1.
  **Güven** < 0,3 ise (vuruşsuz ses: konuşma, gürültü) `LOW_CONFIDENCE` ile durur, proje değişmez, çıkış 1; vuruşları yine de koymak için `--min-confidence 0`. Seçilen vuruş yoksa proje değişmez, çıkış 0, `warnings`'te açıklama.
- **`silence`:** `--json` `{"ok","source","timeBase","thresholdDb","minMs","count","silences":[{"startMs","endMs","durationMs"}],"note"}`. Varsayılan ayar (−35 dB, 400 ms) önbellekten gelir, başka ayar yeniden taranır.
- **`loudness`:** `{"ok","source","timeBase","integratedLufs","lra","truePeakDbtp","shortTermLufs":[{"atMs","lufs"}],"loudest":{"atMs","lufs"}}`. Ses izi yoksa çıkış 1, kod `NO_AUDIO`.
- **`lint`:** metin ya da `--json` `{"ok","fast","errorCount","warningCount","infoCount","findings":[{"kind","severity","atMs","message"}]}`; çıkış kodu: `error` varsa 1, yoksa 0. `--fast` ffmpeg çalıştırmaz (yalnız önbellekteki analizi kullanır).
  Render'lı kontroller projeyi ≤ 480p geçici dosyaya yazar (süre ≈ proje süresinin %10'u), Ctrl+C iptal eder.
- **`moments`:** `{"ok","count","moments":[{"atMs","reasons":["güçlü vuruş (accent), güç 0.93","efekt başlangıcı: flash (fx_3)"]}],"sheet","sheetWidth","sheetHeight"}`.
- **`analyze`:** `{"ok","media":[{"id","kind","path","analysisPath","fromCache","durationMs","hasAudio","bpm","confidence","beatCount","downbeatCount","accentCount","onsetCount","silenceCount","loudness","sceneCutCount","warnings"}],"errors"}`. `--force` önbelleği yok sayar.
- Ses izi olmayan videoda `analyze` başarılıdır (`hasAudio:false`); `beats/silence/loudness` ise `NO_AUDIO` (çıkış 1, hint: ses izli klip ekleyin).

## G46: niyet komutları (`apply` ile)
Büyük işler tek komut: `placeOnBeats`, `alignToBeats`, `snapCutsToBeats` (G77: kesmeleri vuruşa oturt), `cutSilences`, `setPlatform` (biçim: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G46"). Hepsi atomik ve tek geri al adımıdır; önce `vfxcli analyze proje.vfxproj` gerekir (yoksa `ANALYSIS_MISSING`).
```
vfxcli analyze proje.vfxproj
# "her 2 vuruşa flaş, 9:16" artık TEK komut dosyası (komut.json):
#   [{"command":"placeOnBeats","args":{"effect":"flash","every":2}},
#    {"command":"setPlatform","args":{"preset":"reels"}}]
vfxcli apply proje.vfxproj komut.json
vfxcli apply proje.vfxproj kes.json --dry-run     # kes.json: {"command":"cutSilences","args":{"dryRun":true}} ya da --dry-run: dosyaya yazmaz
vfxcli render proje.vfxproj --out reels.mp4 --height 1920 ; vfxcli lint proje.vfxproj --fast
```
`beats --place` aynen çalışmaya devam eder (çıktısı değişmedi); `placeOnBeats` ondan fazlasını yapar (paket, preset, güce göre şiddet, aralık).

## G69: AMV darbe karesi ve vuruşta geçiş (`apply` ile)
İki niyet komutu (biçim: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G69"); ikisi de tek geri al adımıdır.
```
vfxcli analyze proje.vfxproj                      # vuruşlar (placeTransitionsOnBeats için şart; hitFrame için gerekmez)
# "her 4 vuruşta kaydırma geçişi" (komut.json):
#   [{"command":"placeTransitionsOnBeats","args":{"transition":"push","every":4}}]
# "3,2 sn'de darbe karesi":
#   [{"command":"hitFrame","args":{"atMs":3200}}]
vfxcli apply proje.vfxproj komut.json
vfxcli contact-sheet proje.vfxproj --at 3200,3300,3450,3650 --out darbe.png
```

## G63: arka planı kaldır — renk anahtarı (`keycolor`)
`colorkey` efekti bir zemin rengini (yeşil/mavi perde, siyah, beyaz) saydam yapar; katmanları üst üste koymak için gerekir. Efekt biçimi: [EFEKT_YAZMA.md](EFEKT_YAZMA.md) §16.
`keycolor` yalnız rengi hesaplar (belgeyi değiştirmez); sonra mevcut komutlarla TEK Batch'te uygulanır:
```
vfxcli keycolor proje.vfxproj --clip cl_2 --at 1500
# {"ok":true,"clip":"cl_2","atMs":1500,"color":"#00B140","coverage":0.987,"confidence":1.0}
# komut.json:
#   [{"command":"addEffect","as":"ck","args":{"effect":"colorkey","clip":"cl_2","startMs":0,"untilEnd":true}},
#    {"command":"setParam","args":{"id":"$ck","name":"keyColor","value":"#00B140"}}]
vfxcli apply proje.vfxproj komut.json
vfxcli frame proje.vfxproj --at 1500 --out kare.png ; vfxcli lint proje.vfxproj --fast
```
- `--at` PROJE zamanı (verilmezse klibin ilk karesi; klibin dışındaysa klibe sıkıştırılır). Video ve foto klibi olur.
- `warning` varsa (`coverage` < 0,35: kenarda tek baskın renk yok) rengi elle seçin; efekt yine de eklenebilir.
- Hata: klip yok → `NOT_FOUND` + "bunu mu demek istediniz: cl_1"; medya dosyası yok → `NOT_FOUND`; çıkış kodu 1.
- `lint`: `COLORKEY_ON_TRACK` (efekt izinde: tuval saydam olur), `COLORKEY_MIX` (Karışım % < 100 etkisiz), `COLORKEY_NOTHING_BELOW` (altında görüntü yok; bilgi).
- `untilEnd:true`: anahtar klip sonuna kadar sürer (60 sn sınırı yok); klip uzatılır ya da kırpılırsa kendiliğinden uyar.

## G72: işarete ad ver (`setMarker`, `apply` ile)
Yeni alt komut yok; `commands` çıktısında şemasıyla görünür (biçim: [PROJE_BICIMI.md](PROJE_BICIMI.md) "G72").
```
# komut.json: [{"command":"addMarker","as":"m","args":{"atMs":2000}},{"command":"setMarker","args":{"id":"$m","label":"Nakarat"}}]
vfxcli apply proje.vfxproj komut.json
```
`label: ""` adı kaldırır; bilinmeyen kimlikte hata mevcut işaretleri listeler.

## G70: "Güç" üst sınırı (`intensityMax`)
- `vfxcli catalog` ve `vfxcli describe-effect` çıktısında efektin Güç sınırı 4'ten küçükse `intensityMax` alanı vardır (ör. `mono`, `tunnel` = 1; `rain` = 1.25; `radialburst` = 2). Alan yoksa sınır 4'tür.
- `addEffect` / `setItem` ile sınırın üstünde Güç vermek hata DEĞİLDİR: komut uygulanır, sonuçta `warnings` içinde `INTENSITY_SATURATED: …` döner (görüntü sınırdaki ile aynıdır). Daha güçlü etki için efektin parametrelerini artırın.

## G76: kodla ses efekti (`sfx`, `addSfx`, `placeSfxOnCuts`)
Telifli kitaplık yerine sesler TOHUMDAN formülle üretilir (saf C#, belirlenimli: aynı tür + ayar + tohum = bayt bayt aynı ses).
```
vfxcli sfx list                                        # tür kataloğu: ne duyulur + hangi matematik + ayarlar (JSON)
vfxcli sfx render whoosh --out whoosh.wav              # bir sesi WAV'a yaz, çalıp dinle
vfxcli sfx render impact --out darbe.wav --seed 7 --param pitch=-3 --param durationMs=1200 --param tone=0.3
```
Türler: `whoosh` (geçiş vınlaması), `impact` (darbe), `riser` (yükseliş), `downlifter` (alçalış), `bassdrop` (808 bas düşüşü), `glitch`, `shutter` (deklanşör), `swoosh_rev` (ters ses).
Ortak ayarlar: `durationMs` (60–10000), `pitch` (yarım ton, −12..12), `tone` (0 karanlık … 1 parlak), `intensity` (0..1), `pan` (−1 sol … +1 sağ). `--seed` aynı türün başka çeşidini verir. Kanal başına tepe ≤ −1 dBFS; baş/son 5 ms yumuşak kenar (tık yok).
Projeye koymak `apply` ile (komutlar `commands` çıktısında):
```
# komut.json:
#   [{"command":"addSfx","args":{"kind":"impact","atMs":3200,"seed":7}},
#    {"command":"placeSfxOnCuts","args":{"kind":"whoosh","on":"cuts"}}]
vfxcli apply proje.vfxproj komut.json
```
- `addSfx {kind, atMs, params?, seed?, volume?, track?}`: sesi üretir (önbellek: `%LOCALAPPDATA%\VideoEfektEditoru\sfx`), ses izine klip koyar. Medya havuzuna `synth` tarifiyle girer: WAV silinirse ya da proje başka makineye taşınırsa aynı ses yeniden üretilir. Tek geri al adımı.
- `placeSfxOnCuts {kind, on: cuts|transitions|markers|beats, every?, offsetMs?, fromMs?, toMs?, params?, seed?, volume?, track?}`: her kesmeye/geçişe/işarete/vuruşa bir ses. Yerleşim türe göre: `whoosh` geçişin/kesmenin ORTASINA ortalanır; `impact`, `bassdrop`, `shutter`, `glitch` kesme anında başlar; `riser`, `swoosh_rev` kesmede BİTER (süresi kadar önce başlar); `downlifter` kesmede başlar. i. sesin tohumu `seed + i`. En çok 200 ses; başa sığmayan ses uyarıyla atlanır. `on: beats` için önce `analyze` gerekir. Tek geri al adımı.
- Bilinmeyen tür/ayar hatası "bunu mu demek istediniz" der; aralık dışı ayar geçerli aralığı söyler.

### G76: iki düzeltme
- Efekt zamanı sınırı artık ana medyanın değil ZAMAN ÇİZGİSİNİN süresidir (son klip/üretici/yazının sonu): 3 sn video + sonrasında 5 sn üretici varsa 6000 ms'ye efekt konabilir. Çizgide hiçbir şey yoksa eski davranış.
- `vfxcli check-effect` geçiş ya da üretici `.sksl` dosyasında yığın izi basmaz: `{"ok":true,"kind":"transition"|"generator","note":"…"}` döner (ağırlık yalnız efektler için ölçülür).
