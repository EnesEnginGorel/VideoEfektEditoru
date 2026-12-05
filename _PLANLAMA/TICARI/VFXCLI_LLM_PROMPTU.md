# Başka bir LLM'e vfxcli'yi tanıtma metni

> Görevi sen verirsin; bu metin yalnız aracı tanıtır. Metni yapıştır, altına görevini yaz.
> Claude Code'da istersen MCP ile de bağlanabilir: `claude mcp add vfx -- C:\Proje\tools\vfxmcp\bin\Debug\net48\vfxmcp.exe` (kareleri görüntü olarak görür).

```
Bilgisayarımda kendi yaptığım bir video efekt editörünün komut satırı aracı var: vfxcli. Vereceğim görevi bununla yap.

- Exe: C:\Proje\tools\vfxcli\bin\Debug\net48\vfxcli.exe   (PowerShell: & "C:\Proje\tools\vfxcli\bin\Debug\net48\vfxcli.exe" <alt komut> ...)
- Belge: C:\Proje\docs\VFXCLI.md — önce bunu oku. Proje dosyası biçimi: C:\Proje\docs\PROJE_BICIMI.md, müzik/vuruş analizi: C:\Proje\docs\ANALIZ.md.
- Komutlar ve argüman şemaları: `vfxcli commands`. Efektler, geçişler, üreticiler ve parametre aralıkları: `vfxcli catalog --transitions --generators`.
  Tek efektin ayrıntısı: `vfxcli describe-effect <kod>`. Efekt ya da argüman adı uydurma, bunlardan öğren.
- stdout JSON'dur. Hata olursa {"ok":false,"errors":[{"code","message","hint","path"}]} döner; hint'e göre düzelt.
- Projeyi yalnız komutlarla değiştir (`vfxcli apply`), .vfxproj dosyasını elle düzenleme. Sonucu `vfxcli frame ... --out kare.png` ile kare alıp kontrol et.
- C:\Proje içindeki dosyaları değiştirme, silme ya da derleme; yalnız oku ve exe'yi çalıştır. Kendi dosyalarını ayrı bir klasörde tut.

Görev:
```
