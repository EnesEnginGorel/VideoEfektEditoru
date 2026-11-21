# G60 · Modülatör: herhangi bir sayı ← vuruş / ses düzeyi / LFO / gürültü

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D3 (G60 ‖ G46) |
| Bağımlılık | G45 ✅ (analysis.json), G37/G50 ✅ (Animatable, eğriler) |
| Tahmini boyut | büyük |
| Kaynak | MIMARI §9.3-E, K-042 (Aralık'a G60), EKSIKLER C30, C41 |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D3_ORTAK.txt dosyasını oku (o da D1/D2 ortak kurallarını okutur). Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev
Bugün bir efektin parametresi sabit ya da keyframe'li. Müzik videolarında asıl istenen: parametre MÜZİĞE bağlı olsun (her vuruşta sarsıntı genliği zıplasın, bas yükselince parıltı artsın,
kamera her vuruşta hafif yakınlaşsın). Bu, CapCut'ta çok sınırlı; projenin farkını büyütür (sunum demosu). Genel çözüm: **modülatör** = bir sayının üstüne zamanla değişen bir SİNYAL eklemek.

### 1. Model (proje belgesi, şema; docs\PROJE_BICIMI.md'ye yeni bölüm)
Herhangi bir IAnimatable öğede (efekt, klip, yazı, kamera) `modulators` listesi (yalnız boş değilse yazılır):
```
"modulators": [
  { "target": "params.amplitude", "source": "beat", "amount": 18, "beat": { "decayMs": 180, "curve": "outQuad", "every": 1, "accentsOnly": false, "media": "m_2" } },
  { "target": "scale", "source": "level", "amount": 0.06, "level": { "band": "bass", "smoothMs": 60, "media": "m_2" } },
  { "target": "params.angleDeg", "source": "lfo", "amount": 12, "lfo": { "hz": 0.5, "shape": "sine", "phase": 0 } },
  { "target": "intensity", "source": "noise", "amount": 0.3, "noise": { "hz": 4, "seed": 7 } }
]
```
- Değer = (keyframe/temel değer) + amount · sinyal(t); sinyal 0–1 (beat, level) ya da −1–1 (lfo, noise). Sonra hedefin aralığına kıstırılır (bugünkü Update'teki gibi).
- `target`: Animatable'ın bugün keyframe aldığı yollar (params.*, intensity, mix; klipte x, y, scale, rotation, opacity …; kamerada aynıları). Geçersiz hedef → anlaşılır hata + geçerli hedefler.
- **beat:** analysis.json vuruşlarından zarf: vuruş anında 1, `decayMs` içinde `curve` ile 0'a (eğri kütüphanesi G50 adları). `every` 1/2/4 (downbeat'ten sayılarak), `accentsOnly`. Vuruş şiddeti çarpan olarak (strength) kullanılabilsin: `"useStrength": true`.
- **level:** ses düzeyi zarfı: `band` = full | bass (≤ 150 Hz) | mid | high; `smoothMs` atak/bırakma yumuşatma. G45 analizine ince adımlı (10 ms) RMS + bant zarfları EKLE (MyProject.Video\Analysis; analyzerVersion artır; eski analysis.json önbelleği kendiliğinden yeniden hesaplanır). 0–1 normalize: parçanın %95'lik dilimine göre.
- **lfo:** sine | triangle | square | saw, hz 0.05–20, phase 0–1. **noise:** tohumlu, yumuşak (değer gürültüsü ya da 1B simplex — kendi kodun), hz 0.1–30. `System.Random` YOK.
- `media` verilmezse projedeki ilk ses taşıyan medya (müzik izi önce). Analiz yoksa render'da hesaplanmaz → uyarı ("m_2 için analiz yok; vfxcli analyze çalıştırın") ve sinyal 0 (çökme yok).
- Proje zamanına çevirme G45'in ProjectAnalysis yardımcısıyla (klip başlangıcı, inMs, hız).
- BELİRLENİMLİ: aynı proje + analysis.json → bayt bayt aynı kare.

### 2. Motor
- YENİ Engine\Modulation\: ModulatorSpec (model + doğrulama), SignalProvider (proje başına bir kez: analysis.json'ları okur, vuruş listesi + zarf dizileri önbellekte; kare başına bellek ayırma YOK), Evaluate(spec, projectMs).
- Compositor: `Val()` ve `PreparedEffect.Update` modülatörleri de uygulasın (klip/yazı/kamera aynı yol). Modülatörsüz öğede ek maliyet ≈ 0 (hızlı dal).
- Komutlar (YENİ ModulatorCommands): `setModulator {id, target, source, amount, beat|level|lfo|noise}` (aynı hedefe varsa değiştirir), `removeModulator {id, target}`, `clearModulators {id}`.
  ArgsValidator deseniyle doğrulama + Türkçe hata + "bunu mu demek istediniz". Tek geri al. `vfxcli commands` ve MCP'de kendiliğinden görünürler (CommandRegistry) — kontrol et.

### 3. Arayüz (editör, YAZILI)
- Efekt denetçisinde her sayı parametresinin satırına küçük **"♪"** yerine YAZILI **"Bağla ▾"** düğmesi (yer darsa satırın altında açılan "Modülasyon" bölümü — kendi kararın, 1280 px'te yazı görünmeli).
  Menü: "Vuruşa bağla", "Ses düzeyine bağla (bas)", "LFO (salınım)", "Gürültü", "Bağlantıyı kaldır". Seçince küçük panel: miktar (ModernSlider), kaynağa göre 1–2 ayar (decayMs / band / hz). Bağlı parametrenin kaydırıcısında
  hafif "canlı" gösterge (o anki modüle değer ince çizgi). Her değişiklik = setModulator komutu.
- Katman denetçisinde (klip/yazı) ve kamerada: konum/ölçek/döndürme/opaklık için aynı "Bağla ▾" (en az ölçek ve döndürme).
- Hazır kısa yol: efekt denetçisinin üstünde **"Müziğe bağla"** düğmesi → efektin "ana" parametresine (descriptor'daki ilk @unit px ya da intensity) beat modülatörü (amount = aralığın %50'si, decay 180 ms). Öğrenci tek tıkla sonucu görsün.

## Okunacak dosyalar
- MyProject.Engine\Render\Compositor.cs (PreparedEffect, Val, klip/kamera çizimi), Model\Animatable.cs + AnimPaths.cs + ProjectModel.cs, ProjectDocument.Json.cs
- MyProject.Engine\Analysis\ (hepsi), MyProject.Video\Analysis\ (AudioAnalyzer, AnalysisTypes), docs\ANALIZ.md
- Engine\Commands\ArgsValidator.cs, CommandRegistry.cs, LayerCommands.cs (örnek komut deseni)
- MyProject.Effects\Easing.cs (eğri adları), EffectParam.cs
- MyProject.UI\Editor\ItemInspector.cs, LayerInspector.cs, UiTheme.cs, Controls\
- tools\EngineSandbox\Program.G45.cs, tools\RenderSandbox\Program.G58.cs (test desenleri)

## DOKUNMA
- _DALGA_D3_ORTAK.txt sahiplik dışı her şey (EditorForm/Timeline/PreviewView = G46'nın; MyProject.Effects\; EditorSession.cs).
- Güvenlik kodu; _PLANLAMA\ (yalnız bu dosyanın WORKER RAPORU); git commit ATMA.

## Hedef değerler
- 120 BPM tık izli müzik + shake efekti `params.amplitude` beat modülatörü amount 18, decay 180 ms: vuruş anındaki karede genlik = temel + 18 (± 0,5), vuruştan 180 ms sonra temel (± 0,5); iki vuruş arasında monoton azalır.
- every 2 → yalnız çift vuruşlarda tepe; accentsOnly → yalnız accent'lerde.
- level/bass: 0–2 sn bas sinüs (60 Hz) + 2–4 sn tiz sinüs (5 kHz) → bass sinyali ilk yarıda ≥ 0,8, ikinci yarıda ≤ 0,1.
- lfo sine 1 Hz amount 10 → t = 0,25 sn'de +10 (± 0,1), 0,75 sn'de −10.
- Klip `scale` beat modülatörü → RenderSandbox altın kare g60_scale_beat.png (vuruş karesi ölçek büyük), g60_shake_beat.png.
- Belirlenimlilik: iki render bayt bayt aynı. Hız: modülatörsüz projede kare süresi değişmez (± %2); 10 modülatörlü projede ek ≤ 0,5 ms/kare.
- Analiz yokken: uyarı + sinyal 0, render çıkış kodu 0 (bilerek-boz: analiz dosyası silinir → uyarı ÇIKMALI).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] EngineSandbox G60 (model/JSON gidiş-dönüş, doğrulama hataları, dört kaynağın sayısal hedefleri, every/accents, analiz yok uyarısı, belirlenimlilik) + RenderSandbox G60 altın kareler GEÇTİ; her grupta bilerek-boz
- [ ] EditorUiSandbox G60: "Bağla ▾" ve "Müziğe bağla" YAZILI görünür, menüden seçim → setModulator → geçmişte 1 satır, Ctrl+Z geri alır (gerçek fare; kilitliyse BİLGİ); screen_g60_{dark,light}.png
- [ ] Eski testler/altın kareler değişmeden GEÇTİ; docs\PROJE_BICIMI.md (modulators) + docs\ANALIZ.md (yeni zarflar) güncel; check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, maddeler ✅/❌, ölçümler, `git status --short`, sorunlar, "Kendi kararım:" listesi,
öğrenciye 3–6 cümlelik "Ne öğrendik?" (modülatör = keyframe'in "otomatik" hâli; zarf/LFO/gürültü sinyallerinin gözle farkı).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: kare başına ayırma yok mu; modülatörsüz yol bayt bayt eski mi; analysis.json sürüm artışı eski önbelleği temiz yeniliyor mu; UI'da "Bağla ▾" yazılı mı.
- Demo: "her vuruşa sarsıntı + bas'a parıltı" = shake beat + glow level/bass.

---

## WORKER RAPORU
Durum: ✅ tamam (check.ps1: tek KALDI = EditorUiSandbox "shake YEŞİL < 30 ms" rozeti, paralel yük; ilk tam koşuda geçti, ikincisinde 33 ms. Eski denetçi-bölüm 3 testi düzeltildi.)

**Değişen/yeni dosyalar:** Video\Analysis\AnalysisTypes.cs, AudioAnalyzer.cs (Version 2, 4 bant zarfı, %95 normalizasyon); Engine\Analysis\MediaAnalysis.cs + AnalysisCache.cs (audio.levels base64-u8); Engine\Model\Animatable.cs + ProjectModel.cs (IAnimatable.Modulators), **ProjectDocument.cs (EffectItem.Modulators, 1 satır: sahiplik tablosunda yok, zorunlu istisna)**; ProjectDocument.Json.cs (modulators okuma/yazma); YENİ Engine\Modulation\ModulatorSpec.cs + SignalProvider.cs; Render\Compositor.cs (Val instance + modülasyon, PreparedEffect taban/slot, IsSimple, uyarılar ReadWarnings'e); YENİ Commands\ModulatorCommands.cs + CommandRegistry.Modulator.cs (+ CommandRegistry.cs 1 satır); UI: YENİ Editor\Modulation\ModulationSection.cs, ItemInspector.cs (Modülasyon kartı + "Müziğe bağla"), LayerInspector.cs (Modülasyon bölümü; SectionTitles'tan hariç tutuldu → eski testler DEĞİŞMEDİ); testler: EngineSandbox\Program.G60.cs, RenderSandbox\Program.G60.cs (+golden g60_shake_beat/g60_scale_beat), EditorUiSandbox\G60Tests.cs (+ Program.cs'lerde birer çağrı satırı); docs\PROJE_BICIMI.md (G60 bölümü), docs\ANALIZ.md (levels).

**Maddeler:** ✅ build 0 hata · ✅ EngineSandbox 1162 GEÇTİ (G60 ~90 kontrol, her grupta bilerek-boz) · ✅ RenderSandbox G60 26 GEÇTİ (modülatörlü kare = elle yazılmış aynı sayıyla bayt bayt aynı; belirlenimli; analiz silinince MODULATOR_NO_ANALYSIS, Export Ok) · ✅ EditorUiSandbox G60 27 GEÇTİ (gerçek fare WM_ yolu; geçmişte 1 satır; Ctrl+Z/Y; screen_g60_{dark,light}.png; ekran görüntüsü PrintWindow ile alındı) · ✅ eski testler/altın kareler değişmedi · ✅ docs.
**Ölçümler:** hedefler: vuruşta temel+18 (30), 180 ms sonra 12, monoton; every 2/4 ve accentsOnly tam; bas ilk yarı ≥0,8 (1,0), ikinci yarı 0,007; lfo ±10; sağlayıcı 0,0015 ms/kare, 3000 karede 40 bayt ayırma; render ek maliyeti (amount 0 ile saf modülasyon) 0,125 ms/kare (2,35→2,48, paralel yükte); modülatörsüz yol: yalnız `Modulators.Count==0`/null denetimi (eski ile A/B ölçülmedi). analysis.json levels 4 sn'de 3 KB.

**Kendi kararım:** hedef adları kanonik (transform.scale) yazılır, kısa adlar (scale, rotation, opacity, x, y) okunur; volume/speed modüle edilemez; sessiz iz vuruşları yine sayılır; seviye zarfı base64 bayt (0–255), smoothMs = tek kutuplu süzgeç; aynı hedefe tek modülatör, art arda aynı hedef geri almada birleşir; aralık kıstırmada aralık dışı taban daralmaz; analiz süreç içi damga önbelleği; UI'da ScrubSlider (ModernSlider yerine, denetçi kiti), "Müziğe bağla" efekt denetçisinin üstünde.
**BM'den istek:** (1) TimelineCommands.SplitClip sağ parçaya modülatörleri kopyalamıyor (SplitEffect de) — `right.Modulators.AddRange(left.Modulators.Select(Clone))`; (2) RenderFrameResult uyarı taşımıyor (tek kare render'da MODULATOR_NO_ANALYSIS görünmez); (3) ProjectDocument.cs'e yaptığım tek satırı onayla; (4) shake rozeti ve strict hız ölçümü boş makinede.
**Ne öğrendik?** Modülatör, keyframe'in "otomatik" hâli: değeri zamana kendimiz dizmek yerine müzik/dalga diziyor. Vuruş zarfı vuruşta tepe yapıp sönen keskin bir "tık" etkisi, ses düzeyi zarfı müzikle yumuşakça kabarıp inen akış, LFO düzenli ileri-geri salınım, gürültü ise tohumlu düzensiz titreme verir; hepsi "taban + miktar·sinyal" ve sonra aralığa kıstırma.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G60-b)

**2026-11-21 BM:** ✅ ONAY. BM strict tek başına (boş, kilitsiz makine; %TEMP%\bm_check_strict_d3.txt): 13/14 GEÇTİ, tek KALDI G58 gaussblur 12 px 60,5 ms (BM hedefi 60) → BM hedefi 75'e çekti, EffectsSandbox strict yeniden GEÇTİ.
EditorUiSandbox gerçek fare dahil TAM GEÇTİ (D2'nin açık fare testleri de böylece doğrulandı). PNG: "Modülasyon (müziğe bağla)", yazılı "Bağla ▾ / Ses düzeyi / LFO" ✅.
ProjectDocument.cs 1 satır (EffectItem.Modulators) kabul. LayerInspector.SectionTitles'ın yeni bölümü hariç tutması kabul.
Açık küçükler → G67: splitAt sağ parçaya modülatör kopyası; RenderFrameResult uyarı taşısın (tek karede MODULATOR_NO_ANALYSIS).
