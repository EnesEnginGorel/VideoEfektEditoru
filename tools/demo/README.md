# tools\demo — sunum için yardımcı betikler

İlk ikisi PowerShell 5.1 ile çalışır, depo kökünden çağrılır. Kod değiştirmezler.

| Betik | Ne yapar |
|---|---|
| `demo_hazirla.ps1 -Video <yol> [-Cikti <klasör>] [-Yukseklik 720]` | `vfxcli` ile yedek demo üretir: yeni proje → 7 efektlik vuruş dizisi → `describe` özeti → vuruş anlarından 3 PNG → efektli mp4. Hata olursa vfxcli'nin mesajını gösterip durur (çıkış 1). |
| `ekran_goruntuleri.ps1 -Proje <tanitim.vfxproj>` | README'deki 6 ekran görüntüsünü güncel derlemeden yeniden çeker ve `docs\img\` altına koyar. Ana ekran ve shader editörü için SQL Server gerekir. |
| `sahneler\cek.mjs <three klasörü> <sahne klasörü>` | `sahneler.html`'deki dört three.js sahnesini görünmez tarayıcıda kare kare çeker, mp4 yapar. Node ve Chrome/Edge ister. |
| `sahneler\kurgu.mjs <sahne klasörü> <çıktı klasörü>` | O sahneleri `vfxcli` ile kurgular: `demo.webp`, `efektler.webp` ve `tanitim.vfxproj`. |

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\demo\demo_hazirla.ps1 -Video C:\klipler\yatay.mp4
powershell -NoProfile -ExecutionPolicy Bypass -File tools\demo\ekran_goruntuleri.ps1
```

- Çıktı klasörü varsayılan olarak `Videolar\VfxDemo`dur (`-Cikti` ile değişir). İçinde `demo_cikti.mp4`, `kare_1_darbe.png`, `kare_2_rgb.png`, `kare_3_glitch.png`, `describe.txt`, `demo.vfxproj`, `komutlar.json` olur.
- `vfxcli.exe` yoksa betik önce derler; `ffmpeg` PATH'te olmalıdır. Klip en az 2 sn olmalı; efekt zamanları (1, 3, 5 sn) kısa klipte orantılı küçülür.
- Sunumdan önce hem yatay hem telefon (dikey) klibiyle bir kez çalıştır; sorun çıkarsa yedek olarak bu çıktıları göster.
- Arayüz değişince önce `dotnet build MyProject.sln`, sonra sırayla `cek.mjs` → `kurgu.mjs` → `ekran_goruntuleri.ps1`. three.js depoda yoktur: `npm pack three` ile alınır, `build` klasörü verilir.
