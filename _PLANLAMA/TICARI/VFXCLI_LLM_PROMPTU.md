# Başka bir LLM'e vfxcli ile küçük deneme yaptırmak

## Hangi LLM, nasıl?
| LLM türü | Nasıl verilir |
|---|---|
| **Bilgisayarında komut çalıştırabilen ajan** (Claude Code, Codex CLI, Gemini CLI, Cursor ajanı…) | Aşağıdaki metni olduğu gibi yapıştır. Komutları kendisi çalıştırır, PNG'lere bakıp düzeltir. **En iyi yol.** |
| **Claude Code / Claude Desktop** (daha da rahat) | MCP sunucusunu bağla: `claude mcp add vfx -- C:\Proje\tools\vfxmcp\bin\Debug\net48\vfxmcp.exe` (Desktop için docs\MCP.md). Kareyi görüntü olarak görür. Sonra metnin yalnız "Görev" kısmını ver. |
| **Yalnız sohbet eden LLM** (ChatGPT/Gemini web sitesi) | Komut çalıştıramaz. Metni ver; o sana komut yazar, sen PowerShell'de çalıştırıp çıktıyı geri yapıştırırsın. Yavaş ama olur. |

Önce hazırlık (bir kez):
- `C:\VFX_Deneme` klasörünü aç.
- İçine 10–30 saniyelik bir video koy, ör. `klip.mp4`. İçinde müzik olsun (vuruş denemesi için).
- Uygulama derlenmiş olmalı: `C:\Proje\tools\vfxcli\bin\Debug\net48\vfxcli.exe` var, son derleme 2026-12-06.

---

## Yapıştırılacak metin

```
Elimde "Video Efekt Editörü" adlı kendi yaptığım bir Windows video efekt editörü var. Onun komut satırı aracı vfxcli ile
küçük bir deneme yapmanı istiyorum.

## Araç
- Exe: C:\Proje\tools\vfxcli\bin\Debug\net48\vfxcli.exe   (PowerShell'de: & "C:\Proje\tools\vfxcli\bin\Debug\net48\vfxcli.exe" ...)
- Belgesi: C:\Proje\docs\VFXCLI.md — ÖNCE BUNU OKU. Proje biçimi: C:\Proje\docs\PROJE_BICIMI.md (gerekirse).
- stdout JSON'dur. Hata olursa {"ok":false,"errors":[{"code","message","hint","path"}]} döner. hint'i oku, ona göre düzelt.
- Komutların tam listesi ve argüman şemaları: `vfxcli commands`. Efektler ve parametre aralıkları: `vfxcli catalog --transitions --generators`.
  Tek efektin ayrıntısı: `vfxcli describe-effect <kod>`. Bunlardan öğren, efekt adı ya da argüman uydurma.

## Kurallar
- Yalnız C:\VFX_Deneme klasöründe çalış. C:\Proje içindeki HİÇBİR dosyayı değiştirme, silme ya da derleme (yalnız oku ve exe'yi çalıştır). git kullanma.
- Projeyi her zaman komutlarla değiştir (`vfxcli apply`); .vfxproj dosyasını elle düzenleme.
- Her önemli adımdan sonra `vfxcli frame ... --out kareN.png` ile kare al ve görüntüye BAK (görebiliyorsan). Beğenmediğini düzelt.
- Uzun render'ı en sonda yap; denemelerde `--height 360` kullan.

## Görev
C:\VFX_Deneme\klip.mp4 ile 15 saniyelik, müziğe senkron bir "edit" yap:
1. `vfxcli new C:\VFX_Deneme\deneme.vfxproj C:\VFX_Deneme\klip.mp4`
2. Müziği analiz et (`vfxcli analyze`, `vfxcli beats --json`). BPM'i, vuruş sayısını ve güveni bana söyle.
3. Güçlü vuruşlara darbe efektleri koy (ör. sarsıntı, flaş, zoom vuruşu). Hepsine değil, edit hissi verecek kadar (ör. her 2. ya da 4. vuruş, vurgulu olanlar).
   Bir yere renk düzeltme ya da doku (gren/vinyet) ekle. İstersen bir yere hız rampası koy.
4. `vfxcli lint` ile denetle, sorunları düzelt.
5. `vfxcli moments deneme.vfxproj --count 6 --sheet C:\VFX_Deneme\anlar.png` ile özet sayfası çıkar.
6. `vfxcli render deneme.vfxproj --out C:\VFX_Deneme\edit.mp4` ile dışa aktar.
7. Bana şunları anlat:
   - Ne yaptın, hangi komutları kullandın?
   - Nerede zorlandın? Hangi hata mesajı anlaşılmazdı, hangi bilgi eksikti?
   - Aracı bir yapay zekâ olarak kullanmak nasıldı, neyi değiştirirdin?
   Dürüst ol. Bu geri bildirim benim için asıl sonuç.
```

---

## Notlar (senin için)
- Ajan "efekt yok" ya da "komut yok" derse, büyük olasılıkla `catalog` / `commands` çıktısını okumamıştır. "Önce vfxcli catalog'u oku" de.
- Sonuçta en değerli kısım 7. madde: bir yabancı yapay zekânın nerede takıldığı, ürünün "yapay zekâyla konuşarak edit" kozunun gerçek testidir. Getirirsen inceleyip düzeltme listesine çeviririm.
- Telif: denemede kendi videonu ya da telifsiz bir videoyu kullan. Çıkan edit'i paylaşacaksan müziğin lisansına dikkat et.
