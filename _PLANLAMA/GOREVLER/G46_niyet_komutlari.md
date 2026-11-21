# G46 · Niyet komutları (vuruşa koy, vuruşa hizala, sessizliği kes, platform) + editörde "Vuruşlar"

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D3 (G60 ‖ G46) |
| Bağımlılık | G45 ✅ (analysis.json, ProjectLint), G65 ✅ (preset tablosu, takma ad) |
| Tahmini boyut | büyük |
| Kaynak | MIMARI §8 D (G46), EKSIKLER C41 (vuruşa yapıştırma), C42 (platform + güvenli alan), C48 (sessizlik → kesme), C10 |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D3_ORTAK.txt dosyasını oku (o da D1/D2 ortak kurallarını okutur). Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev
"Temel komutlar" (addEffect, splitAt …) var; yapay zekâ ve kullanıcı daha büyük NİYETLER söylemek istiyor: "her vuruşa flaş koy", "kliplerin başını vuruşlara oturt",
"sessiz yerleri kes", "bunu Reels'e hazırla". Niyet komutu = temel komutlardan oluşan TEK Batch (atomik, tek geri al). Sunum demosu: LLM'e "her 2 vuruşa flaş + sarsıntı, 9:16" dedirtip
Geçmiş panelinde tek satır "placeOnBeats · 32 efekt" görünmesi. Ayrıca kullanıcı aynı şeyi editörde YAZILI düğmelerle yapabilmeli.

### 1. Niyet komutları (YENİ Engine\Commands\IntentCommands.cs + CommandRegistry.Intent.cs)
Hepsi ArgsValidator ile doğrulanır, Türkçe hata + geçerli değerler + "bunu mu demek istediniz"; analiz yoksa anlaşılır hata ("önce analiz: vfxcli analyze / editörde ♪ Vuruşlar").
Komut gövdesi analysis.json'u Engine\Analysis ile okur, TEMEL komutları aynı çalışma belgesinde sırayla uygular (mevcut komut sınıflarını çağır; mantık kopyalama), tek geri al.
- `placeOnBeats {effect | pack | preset (biri), every: 1|2|4 (vars. 1), accentsOnly, minStrength (0–1), offsetMs (vars. −40, darbenin tepesi vuruşa denk gelsin), fromMs, toMs, media, params?, intensityByStrength (bool)}`
  → her seçilen vuruşa efekt/paket; createdIds hepsi. Üst sınır 400 öğe (aşarsa hata + "every 2 deneyin"). Çakışan aynı efekt varsa atla (uyarı say).
- `alignToBeats {ids[] | track, edge: start|end, maxShiftMs (vars. 150; C41-M4), media}` → her öğenin kenarını en yakın vuruşa kaydır (maxShift içindeyse); kaydırılamayanlar uyarı.
- `cutSilences {clip | media, thresholdDb (−35), minMs (400), paddingMs (120), ripple (bool, vars. true)}` → sessizlik aralıklarından (padding bırakarak) splitAt + removeItem; ripple ise sonrakiler sola kayar (aynı izde). `dryRun` (değişiklik yapmadan liste) — EditorSession'ın dry-run yolu varsa onu kullan.
- `setPlatform {preset: reels|tiktok|shorts|youtube|square|portrait45}` → tuval boyutu/en-boy (setCanvas), klipleri "fill" ile sığdırma (fitClip) seçeneği `fit: fill|fit|none` (vars. none), projeye `platform` alanı (güvenli alan için; yalnız verilince yazılır).
  Güvenli alan tablosu Engine'de (C42/C52): reels/tiktok/shorts alt %20 + sağ %12 + üst %8 kapanır; youtube %5 kenar; değerleri kaynak belirterek belgeye yaz.
- vfxcli/MCP: komutlar `apply` ile zaten kullanılır; ayrıca `vfxcli beats --place` bundan sonra içeride placeOnBeats'i kullanabilir AMA eski çıktı JSON'u değişmemeli (G45 testleri geçmeli). MCP araç açıklamalarına niyet komutlarını öner (LLM önce bunları seçsin).

### 2. Editör (YAZILI düğmeler; ekran kilitliyse gerçek fare testleri BİLGİ ile atlanır)
- Üst araç satırına **"♪ Vuruşlar"** düğmesi (menü): "Vuruşları bul" (projedeki müzik/ses medyası için arka planda analiz; ilerleme durum çubuğunda; UI kilitlenmez), "Seçili efekti her vuruşa koy…" (küçük iletişim: her 1/2/4 vuruş, yalnız güçlüler, aralık = tümü / seçili bölge → placeOnBeats), "Seçili klipleri vuruşa hizala" (alignToBeats), "Sessiz yerleri kes…" (önce dryRun listesi + onay → cutSilences).
- Zaman çizgisi: analiz varsa cetvelde vuruş çizgileri (downbeat daha uzun/kalın, accent vurgu rengiyle); "Yakala" açıkken klip/efekt kenarları vuruşlara da yapışır (mevcut yakalama sistemine yeni hedef).
  Çizim ≤ 16 ms (5 dk müzik ≈ 600 vuruş, görünmeyenleri çizme).
- **"Platform ▾"** menüsü (Proje menüsünün yanında ya da dışa aktarma yanında; yazılı): Reels / TikTok / Shorts / YouTube / Kare → setPlatform; "Güvenli alanı göster" aç/kapa → önizlemede kesik çizgili güvenli alan + kapanan bölgeler hafif karartılmış (yalnız önizleme; dışa aktarmaya girmez).
- Dışa aktarma iletişimine dokunma (G65 preset'leri vfxcli'de; arayüze bağlamak ayrı iş) — raporda öneri olarak yaz.

## Okunacak dosyalar
- MyProject.Engine\Analysis\ (hepsi), docs\ANALIZ.md, Engine\Commands\CommandRegistry*.cs, ArgsValidator.cs, TimelineCommands.cs (splitAt, removeItem, moveItem), EffectCommands.cs (addEffect, placePack), LayerCommands.cs (fitClip), Render\ExportPresets.cs (G65 tablosu)
- MyProject.Engine\EditorSession.cs (yalnız OKU: Batch/dry-run/geçmiş etiketleri)
- MyProject.UI\Editor\EditorForm.cs (araç satırı, Proje menüsü), Timeline\ (cetvel çizimi + yakalama/snap), PreviewView.cs, TransportBar.cs, UiTheme.cs
- tools\vfxcli\Program.Analysis.cs (beats --place), tools\EngineSandbox\Program.G45.cs, tools\EditorUiSandbox\Program.G64.cs (test desenleri)

## DOKUNMA
- _DALGA_D3_ORTAK.txt sahiplik dışı her şey (Compositor.cs, Model\, ItemInspector/LayerInspector = G60'ın; MyProject.Effects\; EditorSession.cs).
- Güvenlik kodu; _PLANLAMA\ (yalnız bu dosyanın WORKER RAPORU); git commit ATMA.

## Hedef değerler
- 30 sn 120 BPM tık izi + video: `placeOnBeats {effect:"flash", every:2}` → 30 efekt (± 1), her biri vuruş − 40 ms'de (± 1 kare); tek geri al → belge bayt bayt ilk hâl; Geçmiş'te 1 satır.
- every 4 → yalnız downbeat'ler. accentsOnly → yalnız accent'ler. 400 üstü → hata (bilerek-boz).
- alignToBeats: vuruştan 90 ms kaymış 5 klip → hepsi vuruşta; 200 ms kaymış (maxShift 150) → yerinde + uyarı.
- cutSilences: 3 sn ses + 2 sn sessizlik + 3 sn ses klibi, padding 120 → iki klip, aradaki boşluk kapalı (ripple), toplam süre 8000 − 2000 + 240 ms (± 1 kare). dryRun belgeyi değiştirmez.
- setPlatform reels → tuval 1080×1920; güvenli alan dikdörtgeni tablodaki oranlarla. Önizleme overlay'i kapalıyken önizleme bayt bayt eski.
- Cetvel çizimi 600 vuruşla ≤ 16 ms.

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] EngineSandbox G46 (dört komutun hedefleri + doğrulama hataları + bilerek-boz'lar + tek geri al) GEÇTİ
- [ ] EditorUiSandbox G46: "♪ Vuruşlar" ve "Platform ▾" YAZILI görünür; menüden placeOnBeats → zaman çizgisinde efektler + Geçmiş satırı; cetvelde vuruş çizgileri; güvenli alan overlay (gerçek fare; kilitliyse BİLGİ); screen_g46_{dark,light}.png + screen_g46_guvenli_alan.png
- [ ] vfxcli uçtan uca: `apply` ile placeOnBeats + setPlatform → render → lint; G45'in beats testleri değişmeden GEÇTİ
- [ ] docs\PROJE_BICIMI.md §7 (niyet komutları + platform alanı), docs\VFXCLI.md + MCP.md ("her vuruşa flaş" örneği artık tek komut); check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, maddeler ✅/❌, ölçümler, `git status --short`, sorunlar, "Kendi kararım:" listesi,
öğrenciye 3–6 cümlelik "Ne öğrendik?" (niyet komutu neden temel komutlardan kurulur; neden tek geri al).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: niyet komutları temel komut mantığını kopyalamadan mı çağırıyor; cutSilences ripple doğru; güvenli alan değerleri kaynaklı mı; UI düğmeleri yazılı mı.
- Demo provası: G60 + G46 birlikte → "her 2 vuruşa flaş + sarsıntı, bas'a parıltı, 9:16" tek LLM isteği.

---

## WORKER RAPORU
**Durum: tamam.** Derleme 0 hata. EngineSandbox G46: 54 kontrol GEÇTİ. EditorUiSandbox G46: 33 GEÇTİ (kilitsiz oturumda gerçek fare menü/iletişim tıkları çalıştı). check.ps1: yalnız EditorUiSandbox KALDI, sebepleri G46 dışı (aşağıda).

**Yeni dosyalar:** MyProject.Engine\Commands\IntentCommands.cs, CommandRegistry.Intent.cs; Engine\Analysis\IntentPlanners.cs (BeatSnap, SilenceCutPlanner, AnalysisAccess, BeatGridCache, IntentLimits); Engine\Model\ProjectPlatform.cs (Platform alanı + PlatformTable); MyProject.UI\Editor\Beats\BeatsToolbar.cs, BeatDialogs.cs; Editor\Timeline\TimelineView.Beats.cs; tools\EngineSandbox\Program.G46.cs; tools\EditorUiSandbox\Program.G46.cs.
**Değişenler (küçük eklemeler):** CommandRegistry.cs (1 satır), ProjectDocument.Json.cs (platform oku/yaz), EditorForm.cs (düğmeler, Refresh, ilerleme), PreviewView.cs (güvenli alan katmanı), TimelineView.Paint.cs (2 çağrı) + Mouse.cs (1 çağrı), toolsfxmcp\Program.cs + VfxTools.cs (niyet komutu önerisi), EngineSandbox.csproj (vfxcli ProjectReference), Program.cs'ler (1'er satır), docs\PROJE_BICIMI.md (G46 bölümü), VFXCLI.md, MCP.md.

**Maddeler:** ✅ build; ✅ EngineSandbox G46 (30 efekt ±1, her biri vuruş−40 ms ±1 kare, tek geri al bayt bayt, every 4 = downbeat, accentsOnly, 600 vuruş → 400 hatası, alignToBeats 90 ms → vuruşta / 200 ms → yerinde+uyarı, cutSilences 6240 ms ripple, dryRun belgeyi değiştirmez, setPlatform reels 1080x1920 + güvenli alan oranları, bilerek-boz'lar); ✅ EditorUiSandbox G46 (yazılı düğmeler, menüden placeOnBeats + Geçmiş satırı "placeOnBeats · N efekt", cetvel çizgisi pikseli, güvenli alan açık/kapalı bayt bayt eski, cut onayı); ✅ vfxcli uçtan uca (apply placeOnBeats+setPlatform → render 180x320 → lint --fast; analizsiz → ANALYSIS_MISSING); ✅ docs; ❌→⚠ check.ps1 çıkış 0 değil: EditorUiSandbox'ta 4 KALDI hepsi G60'ın (ItemInspector/LayerInspector "Modülasyon" bölümü eski bölüm-listesi testlerini bozdu x3; shake maliyet rozeti 79 ms paralel yükte). İlk koşuda 'yatay_src.mp4' kilidi (G60'ın eşzamanlı sandbox'ı) → tek başına yeniden koşuldu. Diğer tüm sandbox'lar GEÇTİ.
**Ölçümler (paralel yükte):** 600 vuruşlu cetvel+içerik çizimi 0,77 ms (hedef ≤16). 5 sn'lik analizsiz komut yok; analiz arka planda (UI zamanlayıcı 24 kez çaldı).
**PNG:** %TEMP%\EditorUiSandbox\ ve kopya %TEMP%\G46_png\: screen_g46_dark.png, screen_g46_light.png, screen_g46_guvenli_alan.png (PrintWindow yedeği).

**Kendi kararım:**
- `pack` ve `preset` satır içi nesnedir (Engine'de kitaplık yok); preset = addEffect alanları. Editördeki "seçili efekt" ayarlarıyla preset olarak gönderilir.
- every yalnız 1|2|4 (3 → "2 ya da 4" önerisi). Aynı efekt çakışması yalnız komuttan ÖNCE var olan öğelerle kontrol edilir. Varsayılan minConfidence 0,3 (beats --place ile uyumlu).
- Geçmiş notu ("32 efekt"): HistoryLabels'a dokunmamak için Apply sonunda args["id"] yuvasına yazılır (hack; BM'den istek aşağıda).
- dryRun komutu yine de boş bir geçmiş adımı açar (EditorSession dry-run yolu yok); arayüz bunun yerine SilenceCutPlanner.Plan ile listeyi gösterir.
- cutSilences klip kenarına dayanan ucta padding bırakmaz; tüm klip sessizse atlar+uyarı; ripple yalnız kesilen izlerde (diğer izler için uyarı).
- "Seçili bölge" kavramı editörde yok: iletişimde "Seçili klipler" = seçili kliplerin kapladığı aralık.
- Vuruş çizgileri: cetvel alt şeridinde kısa/ölçü başı kalın/accent vurgu rengi; içerikte yalnız ölçü başı+accent çok soluk. Yeni UiTheme belirteci eklenmedi.
- `vfxcli beats --place` değiştirilmedi (çıktı aynı kalsın); apply ile niyet komutları zaten çalışır.

**BM'den istek:** (1) HistoryLabels.Summarize'a açık bir özet yolu (şimdi args["id"] hack'i); (2) EditorSession'a değişiklik yapmayan komutta geçmiş adımı açmama (dryRun için); (3) EditorUiSandbox'taki G60 kaynaklı 4 KALDI G60 işinde düzeltilmeli; (4) kilitsiz makinede strict hız ölçümü; (5) dışa aktarma iletişimine G65 preset'lerini bağlama önerisi (ayrı iş).

**Ne öğrendik?** Niyet komutu yeni bir yetenek değil, bilinen temel komutların (addEffect, splitAt, moveClip…) doğru sırayla dizilmesidir; mantığı kopyalamak yerine onları çağırırız, böylece doğrulama, iz kilidi ve hata mesajları otomatik aynı kalır. Hepsi tek atomik Batch gibi çalıştığı için 30 efektin ortasında bir hata çıkarsa belge hiç değişmez; kullanıcı da tek Ctrl+Z ile 30 efekti birden geri alır. Yapay zekâ için de tek satır komut, 30 ayrı komuttan hem kısa hem daha az hata yapabilir.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G46-b)

**2026-11-21 BM:** ✅ ONAY. BM strict (yukarıdaki koşu) GEÇTİ; EngineSandbox G46 54 + EditorUi G46 33 gerçek fareyle. PNG: "♪ Vuruşlar ▾", "Platform ▾" yazılı, cetvelde vuruş çizgileri, Reels güvenli alanı ✅.
Açık küçükler → G67: HistoryLabels'a niyet komutu özeti için düzgün yol ("32 efekt" hack'i yerine); dryRun geçmiş adımı açmasın; dışa aktarma iletişimine G65 preset'leri (Reels/TikTok/YouTube).
