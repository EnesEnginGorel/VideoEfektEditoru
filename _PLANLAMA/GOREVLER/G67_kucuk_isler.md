# G67 · Küçük işler (D1–D3 incelemelerinden)

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D5 (G47 ‖ G67) |
| Kaynak | G58/G60/G46 BM incelemeleri, SESSION_LOG "G67 küçükler listesi" |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D5_ORTAK.txt dosyasını oku. Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev — altı küçük düzeltme (sırayla; her biri test + bilerek-boz)
1. **splitAt modülatör kopyası:** efekt/klip bölününce (TimelineCommands splitAt / SplitEffect) sağ parça `modulators` listesini KOPYALAMIYOR. İki parça da aynı modülatörleri taşısın (derin kopya). Test: modülatörlü efekti böl → iki parça aynı liste; geri al → tek öğe.
2. **RenderFrameResult uyarıları:** tek kare render'da (RenderService.RenderFrameToPng, vfxcli frame, MCP frame) G60'ın MODULATOR_NO_ANALYSIS gibi hazırlık uyarıları görünmüyor. `RenderFrameResult`'a (public üyeleri koruyarak) uyarı listesi EKLE, vfxcli `frame` JSON'unda `warnings` alanına koy (zaten var olan alanı doldur), MCP frame aracı da göstersin.
3. **Geçmiş etiketi — niyet komutu özeti:** G46, "placeOnBeats · 32 efekt" etiketini args["id"] hack'iyle üretiyor. Düzgün yol: komut sonucu (CommandResult) isteğe bağlı bir `HistorySummary` taşısın; EditorSession etiketi varsa onu kullansın, yoksa bugünkü HistoryLabels. IntentCommands özetini oradan versin. Eski etiketler bayt bayt aynı.
4. **dryRun geçmiş adımı açmasın:** belgeyi değiştirmeyen komut (dryRun, ya da önce/sonra belgesi bayt bayt aynı olan komut) geri al yığınına adım EKLEMESİN, Revision artmasın, Changed olayı "değişmedi" bilgisini taşısın ya da hiç atılmasın (mevcut abonelerin davranışına bak; kendi kararın, raporda). Test: cutSilences dryRun → History sayısı aynı.
5. **Dışa aktarma iletişimine platform hazır ayarları:** MyProject.UI\Export\ iletişimine yazılı "Hazır ayar" seçimi: Özel (bugünkü) · Instagram Reels · TikTok · YouTube Shorts · YouTube — G65'in Render\ExportPresets.cs tablosunu kullan (çözünürlük, crf, ses, sınırlayıcı). Proje `platform` alanı varsa (G46) varsayılan o olsun. ExportUiSandbox G67 testi + screen_g67_export_{dark,light}.png (%TEMP%\G67_png\'ye de kopyala).
7. **Kategori renkleri:** `UiTheme.CategoryColor` G51'in yeni "Stil" ve "Doğa" kategorileri (ve G53 "Geçiş" varsa) için renk tanımlamıyor (gri düşüyor). Koyu + açık temada mevcut paletle uyumlu iki renk ekle (UiTheme ortak dosya: yalnız EKLE).
6. **check-effect passCount:** `vfxcli check-effect` JSON'una `passCount` (EffectTrialResult.PassCount zaten var); docs\VFXCLI.md'ye bir satır.

## Okunacak dosyalar
- MyProject.Engine\Commands\TimelineCommands.cs (splitAt), IntentCommands.cs, CommandInfo.cs, EditorSession.cs + HistoryEntry.cs (+ HistoryLabels), Render\RenderService.cs + RenderService.Compose.cs + ExportPresets.cs, Modulation\ (yalnız OKU)
- MyProject.UI\Export\ (dışa aktarma iletişimi), tools\vfxcli\Program.cs (frame, check-effect), tools\vfxmcp\VfxTools.cs (frame)
- tools\EngineSandbox\Program.G60.cs + Program.G46.cs + Program.G64.cs, tools\ExportUiSandbox\Program.cs (test desenleri)

## DOKUNMA
- _DALGA_D5_ORTAK.txt sahiplik dışı her şey (MyProject.UI\Library\, Effects/Presets/Packs formları, MainMenuExtras = G47'nin). _PLANLAMA\ (yalnız WORKER RAPORU). git commit ATMA.

## Bitti sayılır
- [ ] dotnet build 0 hata; EngineSandbox G67 + ExportUiSandbox G67 (gerçek fare; kilitliyse BİLGİ) GEÇTİ, her maddede bilerek-boz
- [ ] Eski testler (özellikle G46/G60/G64 geçmiş testleri) değişmeden GEÇTİ — değişmesi gereken eski test varsa DUR, raporda "BM'den istek"
- [ ] docs (VFXCLI.md, MCP.md, PROJE_BICIMI.md gerekirse) güncel; check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu)

## Bitince
WORKER RAPORU: değişen dosyalar, 6 madde ✅/❌, `git status --short`, sorunlar, "Kendi kararım:", öğrenciye 3–6 cümle "Ne öğrendik?".
```

---

## WORKER RAPORU
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G67-b)
