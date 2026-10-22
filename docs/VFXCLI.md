# vfxcli — komut satırı yüzü

Proje belgesini ve görüntü üretimini komut satırından yönetir; formla aynı `EditorSession` komutlarını ve aynı `Renderer`'ı kullanır
(önizleme ile çıktı aynı koddan geçer). İnsan ve yapay zekâ aynı komutları kullanır. Exe: `tools\vfxcli\bin\Debug\net48\vfxcli.exe`.

## Alt komutlar
| Komut | Ne yapar |
|---|---|
| `vfxcli commands` | Proje komutları (ad, açıklama, argüman şeması) — JSON dizi |
| `vfxcli catalog` | Efektler ve parametre aralıkları — JSON dizi |
| `vfxcli check-effect <dosya.sksl>` | Yazdığın efekti ayrıştırır, derler, ne kadar ağır olduğunu ölçer (Shader editöründeki Derle ile aynı kod); JSON |
| `vfxcli import <video>` | Videoyu çalışma kopyasına çevirir (önbellekli); `{"workingCopyPath",...}` |
| `vfxcli new <proje.vfxproj> <video> [--force]` | import + boş proje + `setMedia`; dosya varsa `--force` ister |
| `vfxcli apply <proje> <komut.json\|-> [--dry-run]` | Komut ya da komut DİZİSİ (atomik) uygular, kaydeder; `-` = stdin (UTF-8) |
| `vfxcli describe <proje>` | Projenin metin özeti (JSON değil) |
| `vfxcli frame <proje> --at <ms> --out <png> [--height N]` | Tek kareyi efektlerle PNG yazar |
| `vfxcli render <proje> --out <mp4> [--height N] [--no-audio]` | Tüm videoyu efektlerle mp4 yazar; ilerleme stderr'e `%37` |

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
Saat 1033 ms 30 fps'te 31. karedir (zaman kare numarasından hesaplanır). Komut ve efekt listesi için `vfxcli commands` / `vfxcli catalog`.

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
