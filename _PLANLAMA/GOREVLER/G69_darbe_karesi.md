# G69 · Darbe karesi kombosu: radyal patlama + çizgi roman yazısı + hitFrame + vuruşa geçiş (AMV)

| Alan | Değer |
|---|---|
| Faz / Dalga | D8 |
| Bağımlılık | G45/G46 (vuruşlar, niyet komutları), G53 (geçişler), G44 (yazı) ✅; G68 `freezeFrame` (paralel, SÖZLEŞME) |
| Tahmini boyut | orta |
| Durum | 🔨 worker'da |

---

## PROMPT

```
Sen bu projede WORKER'sın (G69). Başmühendisin hazırladığı tek görevi yapacaksın; mimari karar vermeyeceksin, belirsizlikte "Kendi kararım:" diye yaz.
ÖNCE OKU: C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D8_ORTAK.txt (ortak kurallar, freezeFrame SÖZLEŞMESİ, dosya sahipliği), C:\Proje\CLAUDE.md, docs\EFEKT_YAZMA.md (§13–§15 hız ve çok geçiş).

## Neden
AMV'lerde "darbe karesi" (hit frame): vuruş anında görüntü kısa süre donar, çizgi roman gibi posterize/halftone olur, merkezden patlama çizgileri çıkar, üstüne "POW!" yazısı gelir.
Bizde parçaları kısmen var (speedlines, halftone, posterize, zoompunch, yazı wordPop). Eksik: radyal patlama efekti, çizgi roman yazı stili, hepsini tek adımda koyan komut, vuruşlara geçiş koyma.

## Görev
A) **YENİ efekt `radialburst`** ("Radyal Patlama", kategori Darbe, blend varsayılan "screen" ya da "normal" — gerekçe yaz): merkezden N dilim (8–64, `@int`), her dilimin uzunluğu ve parlaklığı
   tohumlu hash ile (System.Random YOK), mod `@choice`: Çizgi / Dolu dilim / Halftone noktaları; merkez X/Y (0–1), iç boşluk yarıçapı, renk, dönme hızı.
   Zarfla büyür: dilimler uEnv ile merkezden dışa uzar. uIntensity ≤ 1'de doyma YOK olsun (Güç 0–2 anlamlı: 2 = daha uzun/kalın çizgi) — öğrenci "Güç 1'den sonra etkisiz" diye şikâyet etti.
   Formülü gözle ne yaptığıyla yorumla (açı = atan(y,x) → dilim indeksi = floor(açı/(2π/N)) …). Hız ≤ 100 ms/kare 1080p (hedef ≤ 40).
B) **Yazı hazır stili "Çizgi roman"** (TextStyle'a EKLE): kalın yazı tipi (Anton/BebasNeue), dolgu sarı #FFD400, kalın siyah kontur (8 px @1080p), dışta beyaz hale, hafif eğim (−8°),
   giriş "pop" + 2 kare titreme (tohumlu), büyük harf. Editörde yazı stil listesinde "Çizgi roman".
C) **Niyet komutu `hitFrame {"atMs","clip"?,"freezeMs"=400,"text"?="POW!","style"?="comic"}`** tek Batch = tek geri al:
   freezeFrame (SÖZLEŞME) + donmuş parçaya posterize (veya halftone) + radialburst + kısa zoompunch + flash + (text varsa) çizgi roman yazısı. Clip verilmezse atMs'teki en üst video klibi.
   G68'in freezeFrame'i henüz yoksa bu parçayı EN SONA bırak; G68 bitince BM sana haber verir. O zamana kadar hitFrame'i `freeze:false` seçeneğiyle (dondurmasız) çalışır yaz ve test et.
D) **Vuruşa geçiş `placeTransitionsOnBeats {"transition","every"=4,"fromMs"?,"toMs"?}`**: vuruş anlarında (analiz önbelleği; yoksa anlaşılır hata) video izindeki klipleri böler ve
   kesimlere geçiş koyar (mevcut addTransition / splitAt komutlarıyla, tek Batch). En çok 200 kesim. "every 4" = ölçü başları.
E) Arayüz: "♪ Vuruşlar ▾" menüsüne "Vuruşlarda geçiş…" (geçiş seçimi + every) ve "Darbe karesi (kafada)" satırları; yazı stil listesine "Çizgi roman".
   Motor↔arayüz eşliği tablosu (ortak kural): radialburst parametrelerinin hepsi efekt panelinde; hitFrame/placeTransitionsOnBeats menüde.

## Hedef değerler
- radialburst: N=24, Çizgi modu, merkez (0,5;0,5): merkezden 0,6×yarıçap dışında, açısı dilim ortasına denk gelen pikseller parlak (≥ 200), dilim arası koyu (≤ 40, siyah girdide); tohum değişince
  dilim uzunlukları değişir, aynı tohum bayt bayt aynı. uIntensity 2 ile 1 arasında görünür fark (ortalama ≥ 4).
- Çizgi roman yazısı: kontur kalınlığı 1080p'de 8 px ±1, dolgu rengi #FFD400 ±3 (RenderSandbox piksel ölçümü).
- hitFrame: 400 ms'lik donmuş parça + efektler tek geri alla tamamen kalkar (belge bayt bayt önceki).

## Bitti sayılır
- [ ] dotnet build MyProject.sln 0 hata; Effects/Engine/Render/EditorUi G69 grupları GEÇTİ (her grupta bilerek-boz); golden g69_*.png.
- [ ] Gerçek fare: "♪ Vuruşlar ▾" → "Darbe karesi" ve "Vuruşlarda geçiş…"; yazı stili listesinde "Çizgi roman". PNG koyu + açık (%TEMP%\G69_png) + darbe karesi kare şeridi (contact-sheet).
- [ ] Eski testler bozulmadı (EffectsSandbox'ta efekt sayısı kontrolleri: yeni efekt eklenince "tam N" kontrolleri kalıyorsa BM'ye sor, kendin değiştirme).
- [ ] EFEKT_YAZMA §11'e satır; PROJE_BICIMI/VFXCLI/MCP'ye örnek: "her 4 vuruşta kaydırma geçişi", "3,2 sn'de darbe karesi".

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, maddeler ✅/❌, hız ölçümleri, motor↔arayüz tablosu, `git status --short`, sorunlar, "Kendi kararım:",
"BM'den istek:", öğrenciye 3–6 cümle "Ne öğrendik?" (radyal patlamanın açı/dilim matematiği gözle). git commit ATMA. check.ps1 KOŞMA.
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- G68 freezeFrame bitince G69'a SendMessage: "freezeFrame hazır, hitFrame'i bağla".
- Bak: hitFrame'de efektlerin klip efekti mi effects izi mi olduğu (donmuş parçaya klip efekti mantıklı); Güç > 1 anlamlı mı.

---

## WORKER RAPORU
**Durum (28.11, güncel):** A–E bitti. BM onayıyla eski sayım kontrolleri güncellendi; **bilinen kalan kontrol YOK** (koşulan grup/sandbox'larda). Gerçek fare yolu ekran kilitli sayıldığı için doğrulanamadı. check.ps1 koşulmadı, commit yok.

### BM onayı (yapıldı)
1. `tools\EffectsSandbox\Program.cs:252` filtreye `&& e.Code != "radialburst"`.
2. `tools\EffectsSandbox\Program.G57.cs:263` `changed` kümesine `"radialburst"`.
3. `tools\EngineSandbox\Program.G44.cs:120,122` 7 stil: ilk 6 eski ad eski sırada + "Çizgi roman" en sonda; metinler "7". `names` dizisine DOKUNMADIM (satır 119; eklenince alttaki "applyTextStyle tek geri al adımı" kontrolü düşüyordu), ad satır 120'de `Concat` ile eklendi.
4. `tools\EditorUiSandbox\Program.G44.cs:75` 6 → 7. (Satır 91'in açıklama metni hâlâ "6 kartın hepsinde" diyor; kontrol bütün kartları sınıyor, onay dışı olduğu için bırakıldı.)

5. `tools\EffectsSandbox\Program.G58.cs:198` atlama koşuluna `|| e.Code == "radialburst"` (efekt iki geçişli; BM: tek geçişe dönülmeyecek).

Onay sonrası koşular: **EffectsSandbox tam 1420/1420** · EngineSandbox tam **1583/1583** · EditorUiSandbox G44 **36/36**. Aşağıdaki test tablosu onaylardan ÖNCEKİ koşudur.

### Değişen dosyalar (benimkiler)
- YENİ `MyProject.Effects\BuiltIn\radialburst.sksl`
- `MyProject.Engine\Model\TextStyle.cs` (halo, tiltDeg, popShake, "Çizgi roman"/comic), `Render\TextRenderer.cs` (hale, eğim, titreme)
- `Commands\IntentCommands.cs` + `CommandRegistry.Intent.cs` (hitFrame, placeTransitionsOnBeats, `BeatCutLimits`)
- `MyProject.UI\Editor\Beats\BeatsToolbar.cs` (2 menü satırı), `BeatDialogs.cs` (geçiş iletişimi); `Text\TextInspector.cs` ("Pop + titreme"), `Text\TextStyleThumbs.cs` (hale ölçeği); `EditorForm.cs` (1 satır: PlayheadMs)
- `docs\EFEKT_YAZMA.md` (§11 satırı), `PROJE_BICIMI.md`, `VFXCLI.md`, `MCP.md` (yalnız ek)
- YENİ `tools\EffectsSandbox\Program.G69.cs`, `EngineSandbox\Program.G69.cs`, `RenderSandbox\Program.G69.cs` + `golden\g69_comic|g69_radialburst|g69_radialburst_nokta.png`, `EditorUiSandbox\G69Tests.cs`; dört `Program.cs`'e birer satır. csproj değişikliği yok.

### Maddeler
- ✅ A radialburst: Darbe, Çizgi/Dolu dilim/Halftone, 8–64 dilim, tohumlu boy+parlaklık, merkez, iç boşluk, renk, dönme, zarfla uzar. N=24 ölçümü: dilim ortası en az 210 (≥ 200), arası 0 (≤ 40); aynı tohum bayt aynı; Güç 1→2 ortalama fark 46,5 (≥ 4), Güç ≤ 1 doğrusal (doyma yok).
- ✅ B "Çizgi roman": 1080p kontur 7,47 px (8 ±1), dolgu R255 G212 B0 (±3), beyaz hale 7,49 px, eğim 7,97°, pop + 2 kare titreme.
- ✅ C hitFrame: G68 `freezeFrame` bağlı ve testli (400 ms donmuş parça + efektler + yazı, tek geri alla belge bayt bayt önceki); `freeze:false` de testli.
- ✅ D placeTransitionsOnBeats: tek Batch, 200 sınırı, analiz yoksa hata.
- ✅ E menü satırları + stil kartı. ⚠️ Tıklamalar: ekran kilitli sayıldı (LogonUI var) → menü açılışı, stil kartı ve "Geçiş koy" doğrudan çağrıyla sürüldü; yalnız sekme tıkı WM_ mesajıyla doğrulandı. **BM kilitsiz koşsun.**
- PNG: `%TEMP%\G69_png` (koyu+açık ekranlar, `g69_darbe_serit.png` kare şeridi, `g69_radialburst_sheet.png`, `g69_halftone_1080.png`).

### Hız (1080p CPU, paralel yükte)
radialburst Çizgi 41,4–41,7 · Dolu 40,9–41,1 · Halftone 46,0–46,5 ms (kapı ≤ 100 ✅; hedef ≤ 40'ın 1–6 ms üstünde). Tek geçişli hâli ≈ 81 / 98 ms idi. Darbe karesi bileşiği (posterize+zoompunch+radialburst+flash+yazı) 55–59 ms. GPU/CPU paritesi: en büyük fark 1/255.

### Test sonuçları
| Koşu | Sonuç |
|---|---|
| EffectsSandbox tam | 1417 geçti, **3 kaldı** (beklenen; sonradan düzeltilenler yukarıda) |
| EngineSandbox tam | 1581 geçti, **2 kaldı** (beklenen) |
| RenderSandbox G69 / G54 / G44 / G58 | 22/22 · 151/151 · 66/66 · 14/14 |
| EditorUiSandbox G69 / G46 / G44 | 28/28 · 32/32 · 35 geçti **1 kaldı** (beklenen) |
| Mcp / PresetUi / Library / ShaderUi | 142 · 118 · 161 · 96, hepsi geçti |

"Halftone noktaları" → "Halftone" adı en son değişti; sonrasında Effects G69 (43/43), Render G69+G54, UI G69 yeniden koşuldu. Koşulmayan: RenderSandbox ve EditorUiSandbox tamamı, VideoSandbox, ExportUi, ThemeUi ve diğerleri, check.ps1. Çözüm derlemesi 0 hataydı; son denemeler G68'in çalışan EditorUiSandbox'ının dosya kilidine takıldı (derleme hatası değil).

### Motor ↔ arayüz eşliği
| Yetenek | Arayüz yolu |
|---|---|
| radialburst ekleme / hazır stiller / zar | Efekt sekmesi → Darbe → Radyal Patlama; "Hazır stiller" kartları; "Rastgele" |
| mode, count, inner, thickness, color | efekt paneli → Parametreler |
| spin, cx, cy, dotSize | efekt paneli → Gelişmiş (cx,cy ayrıca önizleme tutamağı) |
| hitFrame atMs / clip | ♪ Vuruşlar ▾ → Darbe karesi (kafada): oynatma kafası; kafayı kapsayan seçili video klibi |
| hitFrame text / style | sonradan: Yazı denetçisi metin kutusu / stil kartları (boş metin = yazıyı sil) |
| hitFrame look | **menüde seçim yok**; sonradan posterize silinip halftone eklenir |
| hitFrame freezeMs, freeze:false | **yalnız komut/yapay zekâ** (menü satırı iletişimsiz; BM onayı gerekli) |
| placeTransitions transition / every (1,2,4,8) / durationMs | "Vuruşlarda geçiş…" iletişimi |
| fromMs/toMs, track | iletişimde "Seçili klipler"; seçili video klibinin izi (serbest aralık yalnız komut) |
| media, minConfidence | **yalnız komut** (diğer vuruş iletişimlerinde de yok; otomatik) |
| "Çizgi roman" stili | Yazı denetçisi → Hazır stiller |
| giriş popShake + süre | Yazı denetçisi → Giriş → "Pop + titreme" |
| halo (renk, genişlik), tiltDeg | **yalnız stil kartı / setTextStyle** (denetçide ayrı ayar yok; sahiplik "yalnız stil listesi" dediği için eklemedim — BM onayı ya da ek iş) |

### Kendi kararım
- radialburst blend `normal`: screen/add'de siyah etkisiz, manga odak çizgisi siyahtır. İki geçiş (yarı boyutta ışın haritası) hız için; kenar ~1 px daha yumuşak. Güç 1–2: boy +%25, çizgi kalınlığı +%70 (dolu/nokta +%50); 2 üstü büyümez. Hash: tohum+dilimden tek satırlık hash (hashI11u CPU'da pahalıydı).
- "Halftone noktaları" sekmesi panelde kırpılıyordu → seçenek adı "Halftone".
- Yazı: Anton 220 px, hale 7 px, pop 220 ms outBack; titreme pop'tan hemen sonra 2×33 ms, ±14 px/±3°, yön yazı kimliğinden. "comic" takma ad. Yeni alanlar `halo`, `tiltDeg`, giriş türü `popShake`.
- hitFrame: ek argümanlar `freeze`, `look` (varsayılan posterize); efekt sırası posterize→zoompunch→radialburst→flash (klip efekti); yazı ortada, videonun üstündeki boş yazı izi yeniden kullanılır; klip ucundaki vuruşta dondurma bir kare içeri; görüntü/üretici/donmuş klip dondurulmaz.
- placeTransitions: every 1|2|4|8; iz verilmezse en uzun süreli video izi; 100 ms içindeki hazır kesme kullanılır; süre yoksa varsayılan, kısa parçada %80; bölünen klibin sonundaki geçiş sağ parçaya taşınır.
- Darbe karesi durum satırı, yalnız "yeni yazı izi" uyarısında kırmızı olmaz.

### Sorunlar / bilinen sınırlar
1. `freezeFrame` dalgalıdır: darbe karesinden sonraki kesimler müziğe göre `freezeMs` geç kalır (CLI denemesinde 4,5 sn kesimi 4,9'a kaydı). Öneri: `ripple:false` (donma sağ parçanın başından yesin) seçeneği.
2. Aynı klibin iki parçası arasında `fade` görünmez (uyarı veriyor); videonun sesi açıksa eşit güç karışımı aynı sesi ortada ≈ +3 dB yapar (AudioMixer; dokunmadım).
3. Tuvaldeki yazı seçim çerçevesi `tiltDeg`'i göstermez (Gizmo benim değil).
4. İki worker `%TEMP%\EditorUiSandbox`'ı paylaşıyor: bir G44_ONLY koşum G68'in kilitli dosyası yüzünden başta düştü, yeniden koşunca geçti; G68'e not gönderdim. Son UI koşumu ayrı TEMP + ayrı OutDir ile yaptım.

### BM'den istek
1. (kapandı: sayım kontrolleri 1–5 onaylandı ve yapıldı, yukarıda)
2. `CommandRegistry.Text.cs` açıklamasına `popShake`, `halo`, `tiltDeg` eklensin (dosya benim değil).
3. Eşlik tablosundaki kalın satırlar için onay ya da ek görev (en değerlisi: denetçiye hale/eğim, darbe karesine küçük iletişim).
4. Kilitsiz ekranda `EditorUiSandbox` (G69) gerçek fare koşusu.

### Ne öğrendik? (radyal patlama, gözle)
Her piksel önce merkeze göre "hangi yöndeyim?" diye sorar: atan(y, x) bu yönün açısını verir. Açıyı tam tura bölüp dilim sayısıyla çarpınca tam kısım pikselin kaçıncı pasta diliminde olduğunu (floor(açı / (2π/N))), ondalık kısım dilimin ortasına ne kadar yakın olduğunu söyler. Ortaya yakınsa boyanır, kenara yakınsa boş kalır; genişlik açının oranı olduğu için ışın dışa gittikçe kendiliğinden kama gibi kalınlaşır. Her dilim numarası bir "zar" (hash) atar ve ışının boyunu belirler; aynı tohum hep aynı zarı verir. Zarf büyüdükçe ışının ucu merkezden dışa yürür. Hız için ışın haritası yarı boyutta çizilip büyütülür: dörtte bir piksel, yaklaşık yarı süre.

### `git status --short` (G68'in dosyaları dahil)
```
 M MyProject.Engine/{Analysis/ProjectLint.cs, Audio/AudioMixer.cs, Commands/CommandRegistry.Intent.cs, Commands/CommandRegistry.cs, Commands/IntentCommands.cs, Commands/TimelineCommands.cs, Model/ProjectModel.cs, Model/TextStyle.cs, Model/Timeline.cs, ProjectDescriber.cs, ProjectDocument.Json.cs, Render/Compositor.cs, Render/RenderService.Compose.cs, Render/TextRenderer.cs}
 M MyProject.UI/Editor/{Beats/BeatDialogs.cs, Beats/BeatsToolbar.cs, EditorForm.cs, LayerInspector.cs, Text/TextInspector.cs, Text/TextStyleThumbs.cs, Timeline/TimelineView*.cs (7 dosya)}
 M docs/{EFEKT_YAZMA,MCP,PROJE_BICIMI,VFXCLI}.md
 M tools/{EditorUiSandbox,EffectsSandbox,EngineSandbox,RenderSandbox,VideoSandbox}/Program.cs
 M _PLANLAMA/{SESSION_LOG,YENI_OTURUM_PROMPTU,YOL_HARITASI}.md
?? MyProject.Effects/BuiltIn/radialburst.sksl
?? MyProject.Engine/{Commands/ClipTimeCommands.cs, Commands/CommandRegistry.ClipTime.cs, Model/SpeedRamps.cs, Render/ReverseSources.cs}
?? MyProject.UI/Editor/Timeline/{ReverseProxyBar.cs, TimelineView.ClipTime.cs}   ?? MyProject.Video/ReverseProxy.cs
?? _PLANLAMA/{GOREVLER/G68_klip_zamani.md, GOREVLER/G69_darbe_karesi.md, GOREVLER/_DALGA_D8_ORTAK.txt, MOTOR_ARAYUZ_ESLEME.md}
?? tools/EditorUiSandbox/{G68Tests,G69Tests}.cs
?? tools/{EffectsSandbox/Program.G69.cs, EngineSandbox/Program.G68.cs, EngineSandbox/Program.G69.cs, RenderSandbox/Program.G68.cs, RenderSandbox/Program.G69.cs, VideoSandbox/Program.G68.cs}
?? tools/RenderSandbox/golden/g69_{comic,radialburst,radialburst_nokta}.png
```

---

## BAŞMÜHENDİS İNCELEMESİ
Sonuç: ✅ **onay** (gerçek fare kilitsiz koşusu bekliyor), 28.11.2026.
- PNG: darbe karesi şeridi (1,47–2,00 sn) doğru: donma + posterize + radyal patlama + flaş + "POW!" çizgi roman yazısı girip çıkıyor. radialburst Güç 1→2 farkı 46,5 (doyma yok).
- BM onaylı 5 test satırı (efekt sayımı ×3, yazı stili sayımı ×2). radialburst 2 geçişli 41 ms (kapı 100). hitFrame G68 freezeFrame'e bağlı ve testli.
- BM strict: yukarıdaki G68 incelemesiyle aynı koşu (13 GEÇTİ, EditorUi kilit kaynaklı 15 KALDI → kilitsiz koşu).
- G69-b / D9: freezeFrame'e `ripple:false` (darbe karesi müziği kaydırmasın), CommandRegistry.Text açıklamasına popShake/halo/tiltDeg, denetçiye hale/eğim, darbe karesi menüsüne küçük iletişim (freezeMs/look).
