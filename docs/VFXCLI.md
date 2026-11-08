# vfxcli — komut satırı yüzü

Proje belgesini ve görüntü üretimini komut satırından yönetir; formla aynı `EditorSession` komutlarını ve aynı `Renderer`'ı kullanır
(önizleme ile çıktı aynı koddan geçer). İnsan ve yapay zekâ aynı komutları kullanır. Exe: `tools\vfxcli\bin\Debug\net48\vfxcli.exe`.

## Alt komutlar
| Komut | Ne yapar |
|---|---|
| `vfxcli commands` | Proje komutları (ad, açıklama, argüman şeması) — JSON dizi |
| `vfxcli catalog` | Efektler ve parametre aralıkları — JSON dizi |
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

Ortak seçenekler: `--effects-dir <klasör>` (klasördeki `*.sksl` dosyaları `user/<kod>` olur), `--cache-dir <klasör>` (çalışma kopyaları; import/new).

## Çıkış kodları ve çıktı
- `0` başarı · `1` komut/doğrulama hatası · `2` kullanım hatası (yanlış alt komut/seçenek; "bunu mu demek istediniz" ipucu verir).
- stdout makine çıktısıdır (JSON); ilerleme ve uyarılar stderr'e gider. `render` sırasında Ctrl+C iptal eder: yarım dosya silinir, çıkış 1, kod `CANCELLED`.
- Hata biçimi: `{"ok":false,"errors":[{"code":"UNKNOWN_EFFECT","message":"...","hint":"bunu mu demek istediniz: 'shake'?","path":"batch[0].args.effect"}]}`.
  `code` sabittir (makine karar verir), `message` insan içindir, `path` hatalı yeri gösterir.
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
Geçerliyse çıkış 0 ve `{"ok":true,"code":"benim_efektim","name":...,"params":[...],"estimate1080pMs":85.2,"estimate480pMs":17.0,"weight":"orta","weightText":"..."}`.
Hatalıysa çıkış 1 ve `{"ok":false,"errors":[{"code":"COMPILE_ERROR","line":12,"message":"...","hint":"docs\\EFEKT_YAZMA.md §9"}]}`;
`code` `COMPILE_ERROR` (SkSL derlenmedi) ya da `INVALID_EFFECT_FILE` (üst bilgi/parametre hatası) olur, `line` KENDİ dosyanın satırıdır (0 = satıra bağlanamadı).
Dosya yoksa çıkış 2. `weight`: hafif (≤ 40 ms/kare, 1080p) · orta (≤ 120) · ağır · çok ağır.

Katman komutları (G57-B): `{"command":"fitClip","args":{"id":"cl_1","mode":"fill"}}` (tuvali doldur) · `{"command":"applyAnimation","args":{"id":"cl_1","preset":"fade","kind":"in","durationMs":500}}` (hazır giriş/çıkış, `kenBurns`) · karışım modu: `setClip`/`setText`/`setItem` içinde `"blend":"multiply"` (`normal, screen, add, multiply, overlay, softlight, darken, lighten`).
