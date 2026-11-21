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
**Madde sonuçları:** 1 ✅ splitAt modülatör derin kopyası (efekt + klip; Undo tek öğe) · 2 ✅ RenderFrameResult.Warnings (Compose yolu, ComposedFrame); vfxcli frame `warnings` = PrepareErrors+Warnings; MCP render_frame JSON warnings + özet · 3 ✅ CommandResult.HistorySummary (+CommandContext.HistorySummary), IntentCommands.Note artık args["id"] yazmıyor; eski etiketler aynı · 4 ✅ (dar kapsam, aşağıya bak) dryRun geçmiş adımı açmaz, Revision artmaz, Changed atılmaz · 5 ✅ ExportDialog "Hazır ayar" sekmeleri (Özel · Instagram Reels · TikTok · YouTube Shorts · YouTube), proje platformu varsayılan, ExportUiSandbox G67 (WM_ fare tıkları) + PNG · 6 ✅ check-effect + MCP check_effect `passCount`, VFXCLI.md/MCP.md · 7 ✅ UiTheme.CategoryColor: Stil #B0487F, Doğa #5F8A3A, Geçiş #5A5FC0.

**Değişen dosyalar:** Engine: Commands/TimelineCommands.cs, CommandContext.cs, CommandInfo.cs, IntentCommands.cs, EditorSession.cs, Render/RenderService.cs + RenderService.Compose.cs; UI: Export/ExportDialog.cs, UiTheme.cs (yalnız ekleme); tools: vfxcli/Program.cs, vfxmcp/VfxTools.cs, EngineSandbox/Program.G67.cs (+1 satır Program.cs), ExportUiSandbox/Program.G67.cs (+1 satır Program.cs); docs: VFXCLI.md, MCP.md, PROJE_BICIMI.md.

**check.ps1:** derleme 0 hata; EngineSandbox 1256 GEÇTİ, ExportUiSandbox 69 GEÇTİ, öteki sandbox'lar GEÇTİ. Paralel KALDI'lar: PresetUiSandbox (tek başına 118 GEÇTİ), EditorUiSandbox (ilk koşuda G47 ile ortak %TEMP% önbelleği yüzünden; tek başına 897 geçti, 1 KALDI = G57B ekran görüntüsünde `CopyFromScreen` "İşleyici geçersiz": ekran kilitli, benim kodum değil; BM kilitsiz koşsun). Çıkış kodu bu yüzden 1.
PNG: %TEMP%\G67_png\screen_g67_export_dark.png ve _light.png (kilit nedeniyle PrintWindow yedeği).

**Kendi kararım:** (a) Madde 4: "bayt bayt aynı belge" genel kuralı uygulandığında G46 testi (ikinci placeOnBeats çakışıp hiçbir şey koymaz, ardından iki Undo) 3 kontrolde KALDI; eski test değişmesin diye kural yalnız komutun kendini "değiştirmem" diye işaretlediği dryRun'a (CommandContext.NoChange; belge de aynıysa; Batch'te hepsi dryRun ise) uygulandı. BM'den istek: genel kural istenirse G46 testindeki ikinci `s.Undo()` kaldırılmalı, sonra Commit'teki `noChange &&` koşulu silinmeli. (b) YouTube Shorts için ExportPresets tablosunda satır yok; iletişim "tiktok" değerlerini (1920, CRF 20) kullanıyor. (c) "Geçiş" kategorisi EffectCategories.All'da yok (Normalize "Genel" yapar), o yüzden CategoryColor'da ayrıca ele alındı. (d) SplitEffect/klip bölmede Blend/UntilEnd kopyalanmıyor (başka bir hata, dokunmadım).

**Ne öğrendik?** Bir işlem belgeyi değiştirmiyorsa geri al listesine girmemeli; ama "değişmedi" kararını kim verir sorusu önemli: komutun kendi bildirimi güvenli yoldur. Modülatör gibi listeler bölünürken referans değil derin kopya alınmalı, yoksa iki parça birbirini etkiler. Bilerek-boz kontrolleri yanlış beklentiyi (kendi testimdeki iki hatayı da) yakaladı.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G67-b)

**2026-11-21 BM:** ✅ ONAY. Madde 4 dar kapsam (yalnız dryRun) kabul. BM strict tek başına: 13 program GEÇTİ; VideoSandbox "iptal öncesi ffmpeg çalışıyor" yarışıyla KALDI → tek başına GEÇTİ (kararsız test → G67-b).
McpSandbox derleme hatası (iki `ex`) BM düzeltti (exPart). PNG: dışa aktarma "Hazır ayar" ✅ ama Reels seçiliyken Kalite "CRF 18" ve Çözünürlük "Kaynak" seçili kalıyor → G67-b (a).
