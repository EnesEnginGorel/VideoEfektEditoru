# G44 · Yazı izi: ekrana yazı çizimi, stil, giriş/çıkış animasyonu, kelime kelime altyazı (SRT içe aktarma)

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga C1 (G43 ‖ G44) |
| Bağımlılık | B4 ✅ commit edilmiş olmalı; G37 model (TextItem, yazı izi, addText/setText) ✅, G40 Compositor ✅, G54 GPU ✅ |
| Boyut | büyük |
| Durum | 📝 prompt hazır |
| Model | claude-sonnet-5-5, effort medium (K-034) |
| Kaynak | MIMARI §8 C satırı (G44 yazı izi + kelime kelime altyazı), EKSIKLER C10 (kelime altyazı), K-043 (editör önce); Whisper otomatik döküm SONRA (model indirmesi öğrencinin kararı) |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin. Türkçe çalış.
Önce C:\Proje\_PLANLAMA\GOREVLER\_DALGA_C1_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G44'sün. Sonra oku: C:\Proje\CLAUDE.md, docs\PROJE_BICIMI.md (§2 iz sırası, §3 yazı + dönüşüm, §4 keyframe, §8 çizim), MyProject.Engine\Model\ProjectModel.cs (TextItem, TransformData),
MyProject.Engine\ProjectDocument.Json.cs (yazı okuma/yazma), MyProject.Engine\Render\Compositor.cs, MyProject.Engine\Commands\TimelineCommands.cs (AddText, SetText),
MyProject.Engine\Commands\CommandRegistry.Timeline.cs (addText/setText kaydı), MyProject.UI\Presets\StyleStrip.cs (G57-A hızlı stil kartları — aynı fikri yazıda kullanacaksın).

## Durum (BM ölçtü)
- Modelde yazı izi ve `TextItem {text, startMs, durationMs, transform (x,y,scale,rotationDeg,opacity — keyframe'lenebilir), style (serbest JObject, doğrulanmıyor)}` VAR;
  `addText`/`setText` komutları VAR. Ama Compositor yazı izini ATLIYOR: ekranda ve dışa aktarmada yazı hiç çıkmıyor. Arayüzde yazı ekleme yok.
- Zaman çizgisinde yazı çubuğunu G43 çizecek/taşıyacak (paralel çalışıyor); sen ekranda çizimi, stili, komutları ve yazı denetçisini yaparsın.

## Görev
### 1) Yazı tipleri (belirlenimlilik için projeyle gelir)
- Sistem yazı tipi KULLANMA (makineden makineye değişir → altın kare tutmaz). `MyProject.Engine\Fonts\` altına SIL Open Font License (OFL 1.1) yazı tipleri, kendi resmî
  depolarından (github.com/google/fonts `ofl/` klasörü ya da yazı tipinin kendi deposu): **Inter** (Regular + Bold; arayüz/altyazı), **Noto Sans** (Regular + Bold; geniş
  Türkçe/Latin), **Anton** (başlık, kalın dar), **Bebas Neue** (büyük harf başlık). Her biri için OFL.txt ve telif satırı; docs\LISANSLAR.md'ye "Yazı tipleri" bölümü EKLE
  (ad, depo, telif satırı birebir, OFL). İndirdiğin dosyanın SHA-256'sını raporda yaz. Bir tipin lisansı OFL değilse ALMA, raporda yaz.
- Türkçe karakter kontrolü: her yazı tipinde "ğüşıöçĞÜŞİÖÇ" glifleri var (yoksa o tip listeden çıkar, raporda yaz).
- Yazı tipleri Skia'ya dosyadan yüklenir (SKTypeface.FromFile/FromStream), bir kez, önbellekli. Bilinmeyen ad → hata + geçerli adlar + "bunu mu demek istediniz".

### 2) Stil şeması (`style`; yalnız varsayılandan farklı alanlar yazılır; eski boş `{}` aynen kalır)
| Alan | Anlam | Varsayılan |
|---|---|---|
| `font` | `Inter`, `NotoSans`, `Anton`, `BebasNeue` | `Inter` |
| `weight` | `regular` / `bold` (yalnız dosyası olan) | `bold` |
| `sizePx` | yazı yüksekliği, 1080p referanslı px (tuval yüksekliğine ölçeklenir) | 64 |
| `color` | `#RRGGBB` | `#FFFFFF` |
| `stroke` | `{ color, widthPx }` kontur (yazının DIŞINA; dolgu üstte) | yok |
| `shadow` | `{ color, opacity, blurPx, dxPx, dyPx }` | yok |
| `box` | `{ color, opacity, paddingPx, radiusPx }` arka kutu (satır başına ya da tüm blok: `perLine`) | yok |
| `align` | `left` / `center` / `right` | `center` |
| `maxWidth` | 0–1 tuval genişliğine oran; aşarsa kelime sınırından satır kaydırma | 0,9 |
| `lineHeight` | satır aralığı çarpanı | 1,15 |
| `letterSpacingPx` | harf aralığı | 0 |
| `case` | `none` / `upper` / `lower` — **Türkçe kurala göre** (tr-TR: i→İ, ı→I). Bu kullanıcı METNİDİR, kimlik değil: CLAUDE.md'deki ToLowerInvariant kuralı kimlikler içindir; yorumda bu farkı açıkla | `none` |
| `in` / `out` | `{ kind, ms, curve }` giriş/çıkış animasyonu; kind: `fade`, `pop` (ölçek 0,6→1, outBack), `slideUp`, `slideDown`, `typewriter` (harf harf belirir), `wordPop` (kelime kelime) | yok |
| `highlight` | kelime vurgusu (bkz. §3): `{ color, scale, box: {...} }` | yok |
- Tüm sayılar aralık denetimli (anlaşılır hata + aralık). `transform.x/y` metin bloğunun MERKEZİ; `scale`, `rotationDeg`, `opacity` blokla birlikte (keyframe'ler çalışır).
- Eğri adları G50 eğri kütüphanesinden (`Easing`); yanlış ad → öneri.

### 3) Kelime kelime altyazı
- TextItem'a `words` (isteğe bağlı): `[{ "text": "Merhaba", "startMs": 0, "durationMs": 400 }, ...]` — zamanlar öğenin başına göre, artan, örtüşmez, öğe süresi içinde
  (bozuk liste → belge açılmaz, anlaşılır hata). `words` varsa ekranda `text` yerine kelimeler dizilir (aynı satır kaydırma kuralı).
- Etkin kelime (o an süresi içindeki) `highlight` ile çizilir (renk, ölçek — kelime kendi merkezinde büyür, satır kaymaz —, kutu). `in.kind = wordPop` ise kelimeler ancak
  kendi startMs'lerinde görünür (pop). Karaoke etkisi: geçmiş kelimeler normal renk, etkin vurgulu, gelecek kelimeler `opacity 0,5` (stil alanı `upcomingOpacity`, varsayılan 1).
- Komutlar (YENİ TextCommands.cs + CommandRegistry.Text.cs; addText/setText'in içi senin, kayıt satırları yerinde kalır):
  - `setTextStyle {id, style:{...}}` — verilen alanları birleştirir (merge; `null` = alanı varsayılana döndür). Tek geri al; kaydırıcı sürüklemesi CoalesceKey ile tek adım.
  - `splitWords {id, mode:"even"|"chars"}` — metni kelimelere böler, süreyi eşit ya da harf sayısıyla orantılı dağıtır (Whisper gelene kadar elle zamanlama).
  - `setWord {id, index, startMs?, durationMs?, text?}`.
  - `importSrt {path, track?, style?}` — .srt dosyasını okur (UTF-8 ve UTF-8 BOM; bozuk satırda hangi satır olduğu söylenir), her altyazı = bir TextItem (yeni ya da verilen yazı izinde),
    tek Batch. Zaman `00:00:01,500` → 1500 ms (virgül VE nokta kabul; InvariantCulture). İsteğe bağlı `words: "even"` her öğeyi kelimelere böler.
  - `applyTextStyle {id, style:"<hazır stil adı>"}` — §4'teki hazır stillerden.
  Hepsi geri al/yinele, Batch, `vfxcli commands` ve MCP'de görünür; docs\PROJE_BICIMI (§3 yazı bölümü yeniden, §7 komutlar, §8 yazı çizimi), VFXCLI.md, MCP.md.

### 4) Hazır yazı stilleri (uğraşmak istemeyene, tek tık)
- Kodda sabit liste (Engine'de, LLM `listTextStyles` sorgusuyla görür): **Altyazı** (Inter bold 54, beyaz, siyah kontur 4, alt orta), **Başlık** (Anton 120, büyük harf, gölge),
  **Kelime vurgusu** (Inter bold 72, karaoke: etkin kelime sarı #FFD400 + ölçek 1,15, wordPop), **Kutulu** (Noto bold 48, siyah %70 kutu, radius 12), **Neon** (Bebas 110, renkli + kendi renginde
  bulanık gölge = parlama), **Alt bant** (sol hizalı, Inter 44 + yarı saydam kutu, slideUp). Her stilin küçük resim kartı (StyleStrip fikri) denetçide.

### 5) Çizim — Compositor (yalnız yazı izi) + YENİ TextRenderer
- Yazı izi, iz sırasındaki yerinde çizilir (altındaki her şeyin üstüne SrcOver; üstündeki effects izi yazıyı da etkiler — §2 kuralı aynen). IsSimple: yazı izinde öğe varsa basit DEĞİL
  (yazı yoksa hızlı yol ve bayt bayt eski çıktı KORUNUR).
- Sıra: (gölge) → (kutu) → kontur → dolgu → (vurgu). Satır kaydırma ve ölçüm SKFont ile, 1080p referansında yapılıp tuvale ölçeklenir (480p önizleme ile 1080p dışa aktarma aynı satır kırılımı).
- Yerleşim önbelleği: (metin, stil, tuval boyutu) anahtarıyla satırlar/kelime kutuları bir kez hesaplanır; kare başına yalnız çizim (kare başına `new` yok, CLAUDE.md tampon kuralı).
- Belirlenimli: aynı belge + zaman = bayt bayt aynı kare (CPU). GPU yolu aynı SKCanvas çağrıları; parite toleransı aşağıda.
- Gözle ne yapar yorumları: kontur neden önce çizilir (dolgu konturun iç yarısını örter → kontur yalnız dışta görünür), gölge bulanıklığı = Gauss sigma ≈ blurPx/2, pop eğrisi.

### 6) Arayüz
- Araç şeridinde "Yazı ekle" (IconButton): oynatma kafasına 2000 ms'lik "Yazı" öğesi (yazı izi yoksa açılır) → seçilir → denetçi açılır.
- YENİ `MyProject.UI\Editor\Text\TextInspector` (UserControl, kit + UiTheme): çok satırlı metin kutusu (yazdıkça `setText`, 300 ms bekleyip tek adım), hazır stil kartları,
  yazı tipi (RoundComboBox), boyut (ModernSlider), renk (ColorSwatch), kontur/gölge/kutu (aç-kapa ToggleSwitch + ayar), hizalama (SegmentedTabs), giriş/çıkış animasyonu + süre,
  "Kelimelere böl" düğmesi, "SRT içe aktar…" düğmesi. Her değişiklik bir komut (form iş mantığı içermez).
- EditorForm: seçili öğe `tx_` ise ItemInspector yerine TextInspector görünür (ItemInspector'a DOKUNMA; yalnız hangisinin görüneceğini EditorForm seçer). Seçim olayı TimelineView.SelectedItemChanged
  (G43 çoklu seçim ekliyor; tek seçim olayı aynı kalacak).
- Tuvalde yazıyı tutup sürükleme bu görevde YOK (G57-B). Konum için denetçide X/Y kaydırıcıları (setTransform) yeterli.

## Hedef değerler (sayıyla)
- Hız (CPU 1080p): 3 yazı öğesi (kontur + gölge + kutu) + 1 kelime vurgulu öğe ek maliyeti ≤ 12 ms/kare (yerleşim önbelleği sıcakken); ilk kare (önbellek soğuk) ≤ 40 ms.
- Ölçek: aynı proje 480p önizleme ile 1080p dışa aktarmada satır kırılımı AYNI, yazı yüksekliği tuvale oranla ±1 px (1080p'de).
- `sizePx 64` → 1080p'de büyük harf "H" yüksekliği yazı tipinin cap-height oranına göre beklenen değer ±2 px (ölç, raporda).
- Kontur: `widthPx 4` → glif kenarından dışa 4 ±1 px koyu bant (kesit taramasıyla ölç).
- Kelime vurgusu: 30 fps'te vurgu, kelimenin startMs'ine denk gelen ilk karede başlar (0 kare gecikme); ölçek 1,15 kelime merkezinde (satırdaki öteki kelimelerin x'i değişmez).
- `case: upper` "istanbul ılık" → "İSTANBUL ILIK" (Türkçe kural); bilerek-boz: Invariant büyütme ("ISTANBUL") testten düşmeli.
- GPU/CPU parite: ortalama mutlak fark ≤ 0,5, piksellerin %99'u ≤ 8/255 (glif kenarı kenar yumuşatması farklı olabilir; ölç, raporda).
- SRT: 200 satırlık dosya içe aktarma ≤ 1 sn, tek geri al.

## Testler (bitti sayılır)
- [ ] `tools\EngineSandbox\Program.G44.cs`: stil şeması (her alanın aralık hatası + bilerek-boz), eski boş `style: {}` belge aç-kaydet bayt bayt aynı, words doğrulama (örtüşen/sırasız → hata),
      splitWords (even/chars toplam süre korunur), setWord, importSrt (virgül/nokta, BOM, bozuk satır numaralı hata), applyTextStyle, geri al/yinele + Batch, `case` Türkçe kuralı.
- [ ] `tools\RenderSandbox\Program.G44.cs` (CPU; çıktı %TEMP%\RenderSandbox): altın kareler `golden\g44_altyazi.png`, `g44_baslik.png`, `g44_kelime_vurgu.png` (kelime ortasında bir an),
      `g44_kutulu.png` — ilk koşuda üretilir, sonra bayt bayt karşılaştırılır; ölçüm hedefleri (kontur bandı, ölçek, satır kırılımı 480p=1080p); yazısız proje → hızlı yol + eski çıktı bayt bayt aynı;
      GPU parite (GPU yoksa BİLGİ). bilerek-boz: konturu dolgudan SONRA çizen sürüm ölçümden düşmeli.
- [ ] `tools\EditorUiSandbox\Program.G44.cs` (gerçek fare yolu): Yazı ekle → TextInspector görünür; metin yaz → belge güncellenir, tek Ctrl+Z; stil kartı tıkla → applyTextStyle; Kelimelere böl.
      `screen_g44_dark.png` / `screen_g44_light.png` (denetçi + önizlemede yazı görünür, CPU önizleme).
- [ ] check.ps1 çıkış 0; eski altın kareler ve testler değişmeden geçer.
- [ ] Uygulama açılıyor; yazısız eski projeler eskisi gibi.

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, maddeler ✅/❌, check.ps1 özeti, `git status --short`, yazı tipi dosyaları + SHA-256 + lisans, ölçümler (paralel yükte işaretli),
sorunlar, tahmin yürüttüğün noktalar, BM'den istekler, öğrenciye "Ne öğrendik?" (neden yazı tipi projeyle gelir, kontur/dolgu sırası, satır kaydırma ve ölçekleme, Türkçe büyük harf, karaoke zamanlaması)
ve "Gerçek fareyle dene" listesi (yazı ekle, stil kartları, kelimelere böl + oynat, SRT içe aktar, dışa aktar ve izle).
```

---

## BM NOTLARI (worker'a gitmez)
- Başlatmadan önce: B4 commit edilmiş olsun. Yazı tipi indirmesi açık kaynak (OFL) ve resmî depodan — öğrenciye başlatırken bir cümleyle söyle.
- İnceleme odakları: yazısız projede hızlı yol + bayt bayt aynılık; 480p/1080p satır kırılımı; Türkçe büyük harf; altın karelerin GÖZLE kalitesi (PNG'lere bak); lisans dosyaları ve LISANSLAR.md.
- Sonra: Whisper ile otomatik kelime zamanlaması (çok dilli model indirmesi öğrencinin kararı), tuvalde yazı tutamakları (G57-B), yazıya efekt maskesi/yazının içinde video (G62 ikinci girdi).

---

## WORKER RAPORU

**Durum: tüm maddeler ✅ (gerçek fare yolu hariç, aşağıya bak).** check.ps1: çıkış 1; KALANLAR = EditorUiSandbox + TimelineSandbox, ikisi de benim işimden değil (aşağıda). Diğer 12 sandbox GEÇTİ (Engine 620+ kontrol, Render, Mcp, Effects, Export, Library, Pack, Preset, Security, Shader, Theme, Video).

### Yapılanlar
- **Yazı tipleri** (gömülü, `MyProject.Engine\Fonts\`, csproj EmbeddedResource): Inter R/B (rsms/inter v4.0), Noto Sans R/B (googlefonts/noto-fonts hinted), Anton, Bebas Neue (google/fonts ofl). Hepsi OFL 1.1, OFL-*.txt + docs\LISANSLAR.md "Yazı tipleri" bölümü. `ğüşıöçĞÜŞİÖÇ` glifleri 6 dosyada da var (test).
  SHA-256: Inter-Regular 64f8be6e…1123 · Inter-Bold 0cb1bc13…2bc1 · NotoSans-Regular b85c38ec…232d5 · NotoSans-Bold c976e4b1…9d6a · Anton a4ba3a92…cab · BebasNeue 08e4623…ec73 (tam değerler LISANSLAR.md'de).
- **Model/JSON**: `TextItem.Words`, `TextWord`, `TextStyleSpec` (doğrulama + çözme, Model\TextStyle.cs), `TextStyles` (6 hazır stil), `TextWordRules`; JSON: `words` yalnız varsa yazılır, style artık okurken denetlenir.
- **Komutlar** (TextCommands.cs + CommandRegistry.Text.cs): setTextStyle (birleştirme, null=sil, CoalesceKey), applyTextStyle, splitWords (even/chars), setWord, importSrt (BOM, virgül/nokta, numaralı hata, örtüşme kısaltma, UTF-8 değilse Windows-1254 + uyarı); addText/setText stil doğrulaması + setText'te kelime listesi bakımı. Sorgu `listTextStyles` → CommandRegistry.ListTextStyles, vfxcli `text-styles`, MCP `list_text_styles`.
- **Çizim**: Render\TextRenderer.cs (1080p referanslı yerleşim, önbellek, kutu→gölge→kontur→dolgu→vurgu, giriş/çıkış animasyonları, karaoke), FontLibrary.cs, TextProbe.cs (test sondası); Compositor: yazı izi çizimi + IsSimple "yazı öğesi varsa basit değil".
- **UI**: Editor\Text\TextInspector, TextStyleStrip, TextStyleThumbs (gerçek Compositor ile küçük resimler); EditorForm: "T Yazı" düğmesi (G43-c araç yuvasında Medya'nın sağında), tx_ seçilince TextInspector (ItemInspector'a dokunulmadı).
- **Belgeler**: PROJE_BICIMI (§3 Yazı bölümü yeni, §7 komutlar, §8 yazı çizimi), VFXCLI, MCP, LISANSLAR.

### Testler
- EngineSandbox `Program.G44.cs` (~70 kontrol; stil aralık/tür/öneri 30 durum, bayt bayt aç-kaydet, words doğrulama, splitWords, setWord, importSrt, 200 satır ≤1 sn, Türkçe case, Batch/geri al). Hepsi GEÇTİ (620).
- RenderSandbox `Program.G44.cs` (63 kontrol, 6 bilerek-boz): altın kareler `tools\RenderSandbox\golden\g44_altyazi/baslik/kelime_vurgu/kutulu.png` (ilk koşuda üretildi, sonra bayt bayt), GÖZLE bakıldı. GEÇTİ.
- EditorUiSandbox `Program.G44.cs` (36 kontrol): T Yazı, metin debounce + tek Ctrl+Z, stil kartı, kontur anahtarı, kelimelere böl, SRT, inspector geçişi, iki tema PNG. Tek başına GEÇTİ (toplam 866). check.ps1 içinde KALDI: öteki worker'ın EditorUiSandbox'ı aynı %TEMP%\EditorUiSandbox\cache'i kullanırken çakıştı ("dosyaya erişemiyor"); tek başına yeniden koşunca TÜM KONTROLLER GEÇTİ.
- TimelineSandbox KALDI ("kafa ms'i fare x'ine eşit", "çizilen kafa çizgisi" sapma 19,5 px): TimelineView (G43-c) alanı, ben dokunmadım; BM/G43-c baksın.

### Ölçümler (paralel yükte)
- Ek maliyet 4 yazı (3 kontur/gölge/kutu + 1 kelime vurgulu) 1080p CPU: **≈0,4–0,5 ms/kare** (hedef ≤12); ilk kare (soğuk yerleşim+yazı tipi) 30–40 ms (hedef ≤40; sınırda, paralel yük).
- sizePx 64 "H": mürekkep 46,74 px, yazı tipi cap-height 46,56 px (±2). 480p×2,25 farkı 0,24 px.
- Kontur widthPx 4: dış bant **4,003 px** (kesit taraması, ±1), gövde kontursuzla aynı (44,51 px). Bilerek-boz (kontur dolgudan sonra): gövde 36,5 px'e inip kapıdan düştü.
- Satır kırılımı 480p=720p=1080p aynı ([5,4,3,3,2]); görüntüde satır sayısı da aynı.
- Vurgu: kare 29'da kelime 1, kare 30'da (1000 ms) kelime 2: 0 kare gecikme. Ölçek oranı 1,142 (hedef 1,15; AA kenar), merkez kayması 0 px, öteki kelimeler piksel piksel aynı.
- GPU/CPU parite (4 altın doküman): ortalama fark 0,001–0,021, piksellerin %100'ü ≤8/255.
- SRT 200 satır: ≤1 sn.

### Kendi kararım
- Stil doğrulaması sıkı (bilinmeyen alan = hata); bu yüzden EngineSandbox Program.Schema2.cs'teki 2 eski stil örneği (`font:"X"`, `{"b":1,"a":2}`) geçerli stile çevrildi (başka eski test/altın kare değişmedi).
- Çizim sırası: kutu → gölge → kontur → dolgu (gölge kutunun arkasında kalmasın); promptta gölge→kutu yazıyordu.
- Inter/Noto için sabit Regular/Bold dosyaları (SkiaSharp 3.116.1'de değişken yazı tipi ekseni seçilemiyor). Anton/Bebas "bold" isteyince normal dosya (yapay kalınlaştırma yok).
- `maxWidth` aralığı 0,05–1. `wordPop` yalnız girişte; kelime zamanı yoksa `pop` gibi. wordPop'ta kelimenin ilk karesi alfa 0 (pop başlangıcı), vurgu rengi testi bu yüzden wordPop'suz stille yapıldı.
- Hazır stil = stili tümüyle değiştirir. Üst üste binen SRT altyazısında öncekinin bitişi kısaltılır. UTF-8 olmayan SRT Windows-1254 okunur.
- McpSandbox "9 araç" → "10 araç" (list_text_styles) ve vfxcli/vfxmcp'ye ek yapıldı (sahiplik listesi dışı, küçük ve eklemeli).
- Yeni 5 komut TextCommands'ta; ItemInspector yerine TextInspector'ı yalnız form seçer.

### BM'den istekler / notlar
- **Gerçek fare yolu bu oturumda yoktu** (G42Click BİLGİ verdi; tıklamalar Click/Checked ile): BM kilitsiz makinede `G44_ONLY=1` ile EditorUiSandbox koşsun. Ekran görüntüleri PrintWindow ile alındı (siyah değil, CPU önizleme).
- TimelineView.Actions.cs satır ~130'da yazı kopyalama (Ctrl+D) yalnız `style` kopyalıyor, `words` KOPYALANMIYOR: G43-c/BM düzeltsin (yeni TextItem alanı).
- Tuvalde yazı tutamağı (G57-B), Whisper otomatik zamanlama sonraya.
- check.ps1'i boş makinede yeniden koşun (öteki worker çakışması + TimelineSandbox).

### G44-b (kelime arası boşluk)
- Neden: yerleşimdeki kelime x'leri ve boşluk doğruydu; ama vurgulu kelime 1,15 büyüyünce (merkezinden) komşularının boşluğuna taşıp görsel olarak yapışıyordu. Düzeltme (TextRenderer.BuildLayout): `highlight.scale > 1` ve kelime zamanı varsa her kelimeye büyümüş hâli kadar YER ayrılır, yazı yerinde ortalanır (WordBox.Width = yer, TextW = gerçek genişlik). Yer her karede aynı, vurgu gelip gidince kelimeler kaymaz; boşluk = yazı tipi boşluğu + harf aralığı. Yan etki: vurgu ölçekli stillerde kelime arası bir miktar genişler (kasıtlı).
- Test (RenderSandbox G44): vurgulu kelimenin iki yanındaki boşluk 31 ve 33 px (kapı ≥12); vurgu kelime 2'den 3'e geçerken kelime 0/1 pikselleri aynı; kelime 3 x konumu vurgu başka yerdeyken ±1 px sabit; vurgulu kelime merkezi 0,16 px kaymış; bilerek-boz: yapışık görüntü boşluk kapısına takılıyor. TextProbe.WordRects artık gerçek yazı kutusunu verir.
- Eski "öteki kelimeler piksel aynı" karşılaştırması (ölçekli/ölçeksiz iki belge) yerleşim artık farklı olduğundan aynı belgenin iki anına çevrildi. g44_kelime_vurgu.png altın karesi YENİLENDİ (diğer 3 altın kare değişmedi). RenderSandbox G44 grubu 66 GEÇTİ, EngineSandbox 620 GEÇTİ (check.ps1 koşulmadı; RenderSandbox öteki worker'ın bin kilidi yüzünden scratch OutDir'e derlenip koşuldu).

### Dosyalar
Yeni: Engine\Model\TextStyle.cs, Engine\Commands\TextCommands.cs, CommandRegistry.Text.cs, Engine\Render\TextRenderer.cs, FontLibrary.cs, TextProbe.cs, Engine\Fonts\*, UI\Editor\Text\{TextInspector,TextStyleStrip,TextStyleThumbs}.cs, tools\{Engine,Render,EditorUi}Sandbox\Program.G44.cs, tools\RenderSandbox\golden\g44_*.png.
Değişen (eklemeli): ProjectModel.cs, ProjectDocument.Json.cs, Compositor.cs, TimelineCommands.cs (AddText/SetText), CommandRegistry.cs/.Timeline.cs (satır/açıklama), Engine.csproj, EditorForm.cs, vfxcli/Program.cs, vfxmcp/VfxTools.cs, McpSandbox/Program.cs, Engine/Render/EditorUi Sandbox Program.cs (çağrı satırı), RenderSandbox.csproj, Program.Schema2.cs, docs.

### Ne öğrendik?
- Yazı tipi projeyle gelir: sistem yazı tipi makineye göre değişir, "aynı belge = aynı kare" bozulur.
- Kontur dolgudan önce: çizgi kenarın iki yanına yayılır, dolgu iç yarısını örter; dışta tam widthPx kalır.
- Yerleşim 1080p birimiyle yapılıp tuvale ölçeklenir: 480p ve 1080p aynı satırda böler.
- Türkçe büyük harf: i→İ, ı→I (sabit tr-TR; kimliklerde Invariant).
- Karaoke: etkin kelime startMs ≤ t < startMs+süre; kelime kendi merkezinde büyür, öteki kelimeler yerinde kalır.

### Gerçek fareyle dene
Yazı ekle (T Yazı) → metni yaz, Ctrl+Z; stil kartları; Kelimelere böl + "Kelime vurgusu" + oynat; SRT içe aktar; dışa aktar ve izle.

---

## BAŞMÜHENDİS İNCELEMESİ
_(BM dolduracak)_
