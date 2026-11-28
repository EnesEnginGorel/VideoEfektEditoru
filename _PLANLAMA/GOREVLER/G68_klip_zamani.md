# G68 · Klip zamanı: hız rampası arayüzü + kare dondurma + ters oynatma (AMV)

| Alan | Değer |
|---|---|
| Faz / Dalga | D8 |
| Bağımlılık | G37 (hız keyframe'i motorda), G43, G57-B (LayerInspector) ✅ |
| Tahmini boyut | büyük |
| Durum | 🔨 worker'da |

---

## PROMPT

```
Sen bu projede WORKER'sın (G68). Başmühendisin hazırladığı tek görevi yapacaksın; mimari karar vermeyeceksin, belirsizlikte "Kendi kararım:" diye yaz.
ÖNCE OKU: C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D8_ORTAK.txt (ortak kurallar, freezeFrame SÖZLEŞMESİ, dosya sahipliği) ve C:\Proje\CLAUDE.md.

## Neden
Öğrenci AMV/edit yapmak istiyor. AMV'nin temel zaman araçları: hız rampası (yavaşla-hızlan), kare dondurma ve ters oynatma.
Motor bugün: ClipItem.Speed 0,1–10 ve "speed" keyframe'lenebilir (Timeline.SourceMs = inMs + ∫hız; ClipLengthMs = SolveTime). Arayüzde yalnız LayerInspector'da düz "Hız" satırı var.
Kare dondurma ve ters oynatma motorda YOK.

## Görev
A) **Hız rampası hazır ayarları** (YENİ Model\SpeedRamps.cs): en az 6 hazır rampa, her biri "speed" anahtarları + eğri (ease) listesi, klibin yerel süresine oranla (0–1) tanımlı:
   "Yavaşla → hızlan" (1 → 0,25 → 1), "Montaj" (1 → 3 → 0,3 → 1), "Kahraman" (1 → 0,2 uzun tut → 1), "Flaş ileri" (1 → 4 → 1), "Yavaşça dur" (1 → 0,15), "Hızlanarak gir" (0,3 → 1).
   Komut `applySpeedRamp {"id":"cl_N","ramp":"<kod>","fromMs"?,"toMs"?}` (aralık verilmezse tüm klip; klibin hız anahtarlarını DEĞİŞTİRİR, tek geri al).
   Klip süresi rampayla değişir (ClipLengthMs zaten hesaplıyor). Sağdakiler: `ripple` (varsayılan true) ile kayar; false ve üst üste binerse hata + ipucu. Raporda gerekçe.
   Arayüz: LayerInspector "Hız ve ses" bölümüne "Hız rampası ▾" (küçük eğri resmi + Türkçe ad) ve "Rampayı kaldır". Zaman çizgisinde hızı anahtarlı klibin üstünde ince hız eğrisi çizgisi.
B) **Kare dondurma**: SÖZLEŞMEYE birebir uy (`freezeFrame`, `freezeAtMs` alanı). Donmuş parça görüntü klibi gibi davranır (DurationMs), kaynağı aynı video, her karede freezeAtMs karesi.
   Kare okuyucu her karede yeniden konumlanmasın: donmuş kare bir kez çözülür ve önbellekte tutulur (render iş parçacığında; döngüde kare boyutlu new byte[] yok).
   Arayüz: LayerInspector'da "Kareyi dondur" (kafadaki an, süre kutusu varsayılan 1000 ms) + zaman çizgisinde klip sağ tık menüsünde "Kareyi dondur". Donmuş parça izde ❄ simgesi + "Donmuş" etiketi.
C) **Ters oynatma**: `setClip {"id","reverse":true}`: klip kaynağı outMs'ten inMs'e oynar (SourceMs ayna: outMs − ∫hız). Hız ve rampa ters klipte de çalışır.
   Çözüm (performans + belirlenimlilik): ters çalışma kopyası. MyProject.Video'da parça parça ters kodlama (ör. 2 sn'lik parçalar `-vf reverse` + `areverse`, sonra ters sırayla birleştir).
   Tüm klibi tek seferde `reverse` filtresine VERME: tüm kareleri belleğe alır. Önbellek: çalışma kopyasının yanında, kaynak yolu + in/out + boyutla anahtarlı; `.part` → doğrula (kare sayısı) → taşı.
   İlk açılışta ilerleme + iptal (iş arka planda, UI donmaz). Ses: ters klipte ses de terstir (areverse); kullanıcı "Ses" satırından kısabilir.
   Arayüz: LayerInspector "Ters oynat" ToggleSwitch + sağ tık menüsünde "Ters oynat". Ters klip izde ⟲ simgesi.
D) Bölme/kırpma/çoğaltma/kopyala-yapıştır yeni alanları (freezeAtMs, reverse) doğru taşır (TimelineCommands + TimelineView.Clipboard ekleri). describe ve lint (donmuş parça > 5 sn "uzun dondurma" BİLGİ) eklenir.
E) vfxcli/MCP: komutlar komut kaydından gelir (ek araç gerekmez); docs'a örnek: "2. saniyede 0,5 sn dondur, sonra ters oynat".

## Hedef değerler
- Donmuş parçanın HER karesi kaynağın freezeAtMs karesiyle BAYT BAYT aynı (aynı çözülmüş kare; RenderSandbox).
- Ters klip: ters klibin k. karesi = düz klibin (n−1−k). karesi; ortalama kanal farkı ≤ 1,5 (yeniden kodlama kaybı), kare numaralı renk desenli test videosunda.
- 1080p'de donmuş parça render ≤ 20 ms/kare (çözme yok). Ters kopya hazırken ters klip render normal klip kadar hızlı (±%20).
- Rampa: "Yavaşla → hızlan" 4000 ms'lik klipte en yavaş an 0,25×; klip süresi yeniden hesaplanır ve zaman çizgisi doğru uzunlukta çizer.
- Geri al: her komut tek adım, Ctrl+Z belgeyi bayt bayt önceki hâline getirir.

## Bitti sayılır
- [ ] dotnet build MyProject.sln 0 hata; kendi sandbox'ların (Engine/Render/Video/EditorUi G68 grupları) GEÇTİ, her grupta bilerek-boz.
- [ ] Gerçek fare testi: LayerInspector'da "Hız rampası ▾" → rampa seç, "Kareyi dondur", "Ters oynat"; zaman çizgisi sağ tık menüsü. PNG koyu + açık (%TEMP%\G68_png).
- [ ] Eski projeler bayt bayt aynı; eski testler bozulmadı (Engine, Render, EditorUi, Timeline, Video tek tek koşuldu).
- [ ] Motor↔arayüz eşliği tablosu raporda (ortak kural).

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, maddeler ✅/❌, hız ölçümleri (paralel yükte), motor↔arayüz tablosu, `git status --short`,
sorunlar, "Kendi kararım:", "BM'den istek:", öğrenciye 3–6 cümle "Ne öğrendik?" (hız eğrisinin altındaki alan = kaynakta kat edilen süre; ters oynatmada neden parça parça kodladın).
git commit ATMA. check.ps1 KOŞMA.
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Bak: ters kopyanın disk/bellek kullanımı, iptal edilince yarım dosya kalıyor mu; donmuş parçada modülatör/efekt zamanı (klip yerel zamanı) doğru mu.
- Sonra: hız rampası eğri düzenleyicisi (sürüklenebilir), optik akışla ağır çekim (RIFE, Aralık sonrası).

---

## WORKER RAPORU

**Durum:** tamamlandı (2026-11-28 sabah). commit atılmadı, check.ps1 koşulmadı. G69 aynı anda çalışıyordu.

### Maddeler
| Madde | Sonuç | Not |
|---|---|---|
| A hız rampası (6 hazır, `applySpeedRamp`, menü + eğri resmi, "Rampayı kaldır", zaman çizgisinde eğri) | ✅ | `Model\SpeedRamps.cs`; `ramp:"none"` kaldırır |
| B kare dondurma (`freezeFrame` sözleşmesi, `freezeAtMs`, tek kez çözülen kare, denetçi + sağ tık, ❄ "Donmuş") | ✅ | G69 aynı komutu kullanıyor |
| C ters oynatma (`setClip reverse`, 2 sn'lik parçalarla ters kopya, `.part` → kare sayısı → taşı, ilerleme + İptal, denetçi + sağ tık, ⟲) | ✅ | `MyProject.Video\ReverseProxy.cs` |
| D böl/kırp/çoğalt/kopyala-yapıştır, describe, lint "uzun dondurma" | ✅ | |
| E vfxcli/MCP (ek araç yok), docs örneği | ✅ | örnek vfxcli ile uçtan uca denendi |
| Hedef değerler | ✅ | donmuş kareler bayt bayt aynı; ters k. = düz (n−1−k). en kötü fark 0,09 (30 ve 29.97 fps); "Yavaşla → hızlan" en yavaş 0,25×; her komut tek geri al, bayt bayt döner |

### Testler (tek tek koşuldu)
- EngineSandbox: **1583/1583 GEÇTİ** (10:12, yeniden derlenip koşuldu). Daha önceki koşulardaki 1–2 KALDI G69'un 7. yazı stiline göre güncellenmemiş G44 testiydi; G69 düzeltti.
- RenderSandbox (tam): 854/854 GEÇTİ. VideoSandbox: 251 GEÇTİ. TimelineSandbox: 82/82. McpSandbox: 142/142. Theme 260, Export 116, Library 161, PresetUi 118, PackUi 25, ShaderUi 96: hepsi GEÇTİ.
- EditorUiSandbox `G68_ONLY=1`: 43/43. Ekran KİLİTLİ (LogonUI var): tık testleri G59 yöntemiyle özel masaüstündeki çocuk süreçte **gerçek fare mesajlarıyla** koştu; PNG'ler CopyFromScreen yerine DrawToBitmap. **BM kilitsiz koşsun** (gerçek masaüstü + gerçek ekran görüntüsü).
- EditorUiSandbox (tam, kilitli ekran): **1096 geçti, 14 KALDI**, G60'ta istisnayla yarıda kaldı. Kalanlar: "6 hazır stil kartı" (G69) + kilitli ekranda gerçek tık isteyen eski kontroller (G46 "Çalıştır", G64 perde 11 kontrol, G60 menü). Atlanan gruplar tek tek: G53 29/29, G59 76/76, G47 49/49 GEÇTİ; G63 ve G64 özel masaüstünde tık kontrollerinin hepsi geçti (28 ve 55; yalnız oradaki ekran görüntüsü adımı `CopyFromScreen` yüzünden durur). **Koşulamayan: G60 (efekt denetçisi menüsü; dosyasına dokunmadım) ve G52** (G69'un G69 grubu da onda). Tam paketi BM kilitsiz koşsun.
- Her grupta "bilerek-boz:" kontrolü var.
- Test sırasında bulunup düzeltilen gerçek hatalar: (1) 29.97 fps'te kopya hazır değilken son kare siyah; (2) süre kaynaktan 1 kare uzunsa küçük son parça boş çıkıyor, ters kopya hiç hazırlanamıyordu (vfxcli örneğinde yakalandı); (3) temalı menü rampa resimlerini ve "Ters oynat" işaretini gizliyordu.
- PNG: `%TEMP%\G68_png\screen_g68_{inspector,timeline,progress,rampmenu}_{dark,light}.png`, `screen_g68_contextmenu_dark.png`.

### Hız (paralel yükte, CPU)
1080p: düz 5–7 ms/kare, ters (kopya hazır) 5–7 ms, donmuş 1,1–1,7 ms. Ters kopya hazırlama: 1080p 90 kare ≈ 0,8–0,9 sn; 320×180 150 kare ≈ 0,5 sn.

### Değişen dosyalar (yalnız G68)
- Yeni: `Engine\Model\SpeedRamps.cs`, `Engine\Commands\ClipTimeCommands.cs`, `CommandRegistry.ClipTime.cs`, `Engine\Render\ReverseSources.cs`, `Video\ReverseProxy.cs`, `UI\Editor\Timeline\TimelineView.ClipTime.cs`, `ReverseProxyBar.cs`, `tools\{Engine,Render,Video}Sandbox\Program.G68.cs`, `tools\EditorUiSandbox\G68Tests.cs`.
- Değişen: `ProjectModel.cs`, `Timeline.cs`, `ProjectDocument.Json.cs`, `CommandRegistry.cs` (1 satır), `TimelineCommands.cs` (split/trim), `Compositor.cs`, `RenderService.Compose.cs`, `AudioMixer.cs`, `ProjectDescriber.cs`, `ProjectLint.cs`, `LayerInspector.cs`, `TimelineView{,.Actions,.Clipboard,.Menus,.Mouse,.Paint,.Shortcuts}.cs`, docs `PROJE_BICIMI/VFXCLI/MCP`, sandbox `Program.cs`'leri.
- `git status --short`'taki diğerleri (Intent*, TextStyle, TextRenderer, Beats*, EditorForm, Text*, radialburst, g69_*, EFEKT_YAZMA, EffectsSandbox) G69'un; `_PLANLAMA` altındaki öteki dosyalar benim değil.

### `git status --short` (10:12, G69 ile ortak çalışma ağacı)
```
 M MyProject.Engine/Analysis/ProjectLint.cs
 M MyProject.Engine/Audio/AudioMixer.cs
 M MyProject.Engine/Commands/CommandRegistry.Intent.cs
 M MyProject.Engine/Commands/CommandRegistry.cs
 M MyProject.Engine/Commands/IntentCommands.cs
 M MyProject.Engine/Commands/TimelineCommands.cs
 M MyProject.Engine/Model/ProjectModel.cs
 M MyProject.Engine/Model/TextStyle.cs
 M MyProject.Engine/Model/Timeline.cs
 M MyProject.Engine/ProjectDescriber.cs
 M MyProject.Engine/ProjectDocument.Json.cs
 M MyProject.Engine/Render/Compositor.cs
 M MyProject.Engine/Render/RenderService.Compose.cs
 M MyProject.Engine/Render/TextRenderer.cs
 M MyProject.UI/Editor/Beats/BeatDialogs.cs
 M MyProject.UI/Editor/Beats/BeatsToolbar.cs
 M MyProject.UI/Editor/EditorForm.cs
 M MyProject.UI/Editor/LayerInspector.cs
 M MyProject.UI/Editor/Text/TextInspector.cs
 M MyProject.UI/Editor/Text/TextStyleThumbs.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Actions.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Clipboard.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Menus.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Mouse.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Paint.cs
 M MyProject.UI/Editor/Timeline/TimelineView.Shortcuts.cs
 M MyProject.UI/Editor/Timeline/TimelineView.cs
 M _PLANLAMA/SESSION_LOG.md
 M _PLANLAMA/YENI_OTURUM_PROMPTU.md
 M _PLANLAMA/YOL_HARITASI.md
 M docs/EFEKT_YAZMA.md
 M docs/MCP.md
 M docs/PROJE_BICIMI.md
 M docs/VFXCLI.md
 M tools/EditorUiSandbox/Program.G44.cs
 M tools/EditorUiSandbox/Program.cs
 M tools/EffectsSandbox/Program.G57.cs
 M tools/EffectsSandbox/Program.cs
 M tools/EngineSandbox/Program.G44.cs
 M tools/EngineSandbox/Program.cs
 M tools/RenderSandbox/Program.cs
 M tools/VideoSandbox/Program.cs
?? MyProject.Effects/BuiltIn/radialburst.sksl
?? MyProject.Engine/Commands/ClipTimeCommands.cs
?? MyProject.Engine/Commands/CommandRegistry.ClipTime.cs
?? MyProject.Engine/Model/SpeedRamps.cs
?? MyProject.Engine/Render/ReverseSources.cs
?? MyProject.UI/Editor/Timeline/ReverseProxyBar.cs
?? MyProject.UI/Editor/Timeline/TimelineView.ClipTime.cs
?? MyProject.Video/ReverseProxy.cs
?? _PLANLAMA/GOREVLER/G68_klip_zamani.md
?? _PLANLAMA/GOREVLER/G69_darbe_karesi.md
?? _PLANLAMA/GOREVLER/_DALGA_D8_ORTAK.txt
?? _PLANLAMA/MOTOR_ARAYUZ_ESLEME.md
?? tools/EditorUiSandbox/G68Tests.cs
?? tools/EditorUiSandbox/G69Tests.cs
?? tools/EffectsSandbox/Program.G69.cs
?? tools/EngineSandbox/Program.G68.cs
?? tools/EngineSandbox/Program.G69.cs
?? tools/RenderSandbox/Program.G68.cs
?? tools/RenderSandbox/Program.G69.cs
?? tools/RenderSandbox/golden/g69_comic.png
?? tools/RenderSandbox/golden/g69_radialburst.png
?? tools/RenderSandbox/golden/g69_radialburst_nokta.png
?? tools/VideoSandbox/Program.G68.cs
```

### Motor ↔ arayüz eşliği
| Motor yeteneği | Öğe | Arayüz yolu |
|---|---|---|
| `freezeFrame id, atMs, durationMs` | video klibi | LayerInspector "Hız ve ses" → "Kareyi dondur" (an = oynatma çizgisi, süre = "Dondurma süresi" kutusu); zaman çizgisi sağ tık → "Kareyi dondur" (1000 ms) |
| `applySpeedRamp ramp` (6 kod) | video klibi | LayerInspector → "Hız rampası ▾" |
| `applySpeedRamp ramp:none` | video klibi | LayerInspector → "Rampayı kaldır" |
| `applySpeedRamp fromMs / toMs` | video klibi | LayerInspector → "Rampa aralığı" (Kafadan sonrası = fromMs, Kafaya kadar = toMs). İkisi birden serbest aralık: yalnız komut/yapay zekâ (iki sınır seçecek arayüz yok) |
| `applySpeedRamp ripple` | video klibi | LayerInspector → "Sağdakiler kaysın" |
| `applySpeedRamp` | ses klibi | reddedilir (rampalı seste ses çalınmadığı için) |
| `setClip reverse` | video klibi | LayerInspector → "Ters oynat"; sağ tık → "Ters oynat" (açıkken "✓") |
| `setClip reverse` | ses klibi | sağ tık → "Ters oynat" (ses klibinin denetçisi yok) |
| ters kopya hazırlığı / iptal / yeniden | ters klip | zaman çizgisi sağ üstünde şerit: "İptal" / "Yeniden dene" (kendiliğinden başlar) |
| `addClip freezeAtMs` / `reverse` | video (ses) | Ctrl+C/V, Ctrl+D, "Sesi ayır" (arayüz bu alanları kendisi gönderir) |
| `trimClip durationMs` | donmuş parça | zaman çizgisinde kenar sürükleme (uzatma komşuya kadar) |
| `trimClip`, `splitAt` | donmuş / ters klip | mevcut kenar sürükleme ve Böl (ters klipte kenarlar aynalı) |
| describe "ters/donmuş", lint `long_freeze` | proje | yalnız komut/yapay zekâ (lint'in editörde paneli yok) |

### Kendi kararım
1. `freezeFrame` `atMs` klibin KESİN içinde (start < atMs < end; `splitAt` ile aynı) — böylece `createdIds` hep [donmuş, sağ, …]. Hızlı klipte kaydırma yuvarlama yüzünden durationMs ±1 ms olabilir (komşuluk/geçiş korunur); hız 1'de tam.
2. Donmuş parçaya yalnız "görünüm" efektleri kopyalanır (sona kadar süren + `ProjectLint.ContinuousEffects`); flaş gibi anlık darbeler kopyalanmaz. Kesimdeki geçiş sağ parçaya aktarılır.
3. Rampa `ripple` varsayılan true: rampa süreyi değiştirir; kapalıyken ya boşluk kalır ya hata. Efekt izleri/işaretler kaymaz (yalnız aynı iz). Rampa değerleri mutlak (klibin sabit hızını değiştirir).
4. `fromMs/toMs` proje (zaman çizgisi) zamanı.
5. Ters kopya anahtarı kaynak + boyut/zaman + kare aralığı: ters klibi kırpmak/bölmek yeni kopya ister (arka planda). Üst küme kopyayı yeniden kullanmadım (çıktı önbellek geçmişine bağlı olurdu).
6. Kopya hazır değilken önizleme asıl kaynaktan okur (doğru, yavaş), ters ses sessiz; dışa aktarma/PNG kopyayı önce hazırlar.
7. İptal ters oynatmayı geri almaz; şerit "Yeniden dene" der.
8. Kapsam: ters klipte kenar sürükleme doğru olsun diye `TimelineView.Actions/Mouse`'ta kırpma matematiğine de dokundum; EditorUiSandbox `Program.cs`'ye adım satırına ek olarak çocuk süreç satırı ve `G68_ONLY` dalı ekledim.

### Sorunlar / bilinen sınırlar
- Rampalı klipte ses çalınmıyor (G42'den beri keyframe'li hız böyle; uyarı veriliyor). AMV için ileride istenebilir.
- Ters oynayan klipte geçişin "pay" kareleri yok: uç kare donar.
- Ortak `%TEMP%\EditorUiSandbox`: iki koşum G69'unkiyle çakıştı (not klasörüne yazdım); sonra TEMP'i ayırarak koştum. G69 o sırada KALDI gördüyse yeniden koşmalı.

### BM'den istek
1. Sahipliğim dışında kalan, **ters klipte kaynak→zaman eşlemesi ayna olmayan** yerler: `Modulation\SignalProvider.cs` (vuruş/ses modülatörü), `Analysis\ProjectAnalysis.cs` (beats/silence/moments proje zamanı), `Analysis\IntentPlanners.cs` (`cutSilences`). Ters klipli projede vuşuşlar yanlış ana düşer → G68-b ya da ayrı görev.
2. (Kapandı) Motor testindeki eski "6 hazır stil" kontrolleri G69 tarafından güncellendi; arayüzdeki "6 hazır stil kartı" kontrolünü benim tam koşumdan sonra yeniden koşmadım.
3. check.ps1 / strict koşu BM'de.

### Ne öğrendik?
Hız eğrisinin altındaki alan, kaynakta kat edilen süredir: hız 0,25'e inince aynı alanı doldurmak için daha uzun taban gerekir, yani klip uzar (yeni süre = kaynak süresi / ortalama hız). Ters oynatmada her karede videoda geriye atlamak çok yavaştır, çünkü video bir önceki anahtar kareden ileri doğru çözülür; bu yüzden bir kez ters bir kopya üretip onu düz oynatıyoruz. ffmpeg'in `reverse` süzgeci bütün kareleri bellekte tutar (1080p'de saniyede yaklaşık 90 MB), o yüzden 2 saniyelik parçaları ayrı ayrı ters çevirip sondan başa birleştirdik. Dondurma ise tek kareyi bir kez çözüp bellekte tutmaktan ibaret, bu yüzden normal oynatmadan bile hızlı.

---

## BAŞMÜHENDİS İNCELEMESİ
Sonuç: ✅ **onay** (gerçek fare kilitsiz koşusu bekliyor), 28.11.2026.
- PNG: hız rampası menüsü (6 rampa + eğri resmi) temiz; donmuş/ters klip çizimi ve ilerleme penceresi koyu/açık temada doğru.
- Hedefler ölçülmüş: donmuş kareler bayt bayt aynı, ters k. = düz (n−1−k). (en kötü 0,09), donmuş 1,1–1,7 ms/kare, ters kopya 1080p 90 kare ≈ 0,9 sn. Motor↔arayüz tablosu raporda.
- BM strict (28.11 10:19, ekran KİLİTLİ): 13 sandbox GEÇTİ (Effects, Engine, ExportUi, Library, Mcp, PackUi, PresetUi, Render, Security, ShaderUi, ThemeUi, Timeline, Video);
  EditorUi 15 KALDI = D7 kilitli koşusundakiyle aynı gerçek-fare kontrolleri (G46 "Çalıştır", G64 perde, G60 menü) → **kilitsiz yeniden koşulacak**.
- G68-b / D9: ters klipte vuruş/ses modülatörü, analiz (beats/silence/moments) ve cutSilences kaynak→zaman eşlemesi ayna değil (BM'den istek 1).
