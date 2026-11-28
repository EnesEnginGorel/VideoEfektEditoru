# MOTOR ↔ ARAYÜZ EŞLEME TABLOSU

Salt-okunur tarama (kod değiştirilmedi, derleme/test/git çalıştırılmadı). Tarih: 2026-11-28.
Kaynaklar: `MyProject.Engine\Commands\CommandRegistry*.cs` + `*Commands.cs` şemaları, `Model\AnimPaths.cs`, `Model\ProjectModel.cs`; arayüz `MyProject.UI\Editor\**`, `Presets\ParamPanel.cs`.

Okuma kılavuzu
- **YOK** = arayüzde bu yeteneğe götüren bir kontrol/menü yok. (Her YOK yine de **Komut kutusu** ile — `Editor\History\CommandBox.cs` — ya da vfxcli/MCP ile çalışır; "YOK" yalnız görsel arayüzü anlatır.)
- **VAR** = bir kontrolü var (yol: panel → kontrol, dosya:satır). **KISMEN** = var ama aralık/seçenek eksik; eksik kısım Not'ta.
- **?** = emin değilim, doğrulanmadı.
- Satır sayıları 2026-11-28 anındaki kaynağa göredir (başka iki worker kod yazıyor; kayabilir).
- LayerInspector = klip/foto/üretici/yazı-katman/kamera paneli (`Editor\LayerInspector.cs`); ItemInspector = efekt/üretici-öğe paneli (`Editor\ItemInspector.cs`); TextInspector = `Editor\Text\TextInspector.cs`.

---

## A. Komut × öğe türü × argüman

### A1. Efekt öğesi (fx_N, effects izi ya da klip efekti)

| Komut / yol | Öğe türü | Argüman ya da alan | Arayüz yolu | Not |
|---|---|---|---|---|
| addEffect | efekt | effect + startMs | VAR: Efekt listesi → ekle `EffectListView.cs:360`; kitaplıktan zaman çizgisine sürükle `EditorForm.cs:1018` (ve :1026) | startMs = bırakılan an |
| addEffect | efekt | params/envelope/intensity/mix/label (preset ile) | VAR: Preset uygula `EffectListView.cs:371` (PresetArgs :375) | Hepsi preset gövdesinden gelir; elle girilemez ama sonradan ItemInspector'dan değişir |
| addEffect | efekt | `clip` (klibe bağlı efekt) | **YOK** (genel yol). Yalnız "Arka planı kaldır" `EditorForm.cs:1318` (colorkey) + yapıştır/çoğalt `TimelineView.Clipboard.cs:188`, `TimelineView.Generator.cs:116` | Klibe herhangi bir efekt (vinyet, bulanıklık…) koymanın arayüz yolu yok; "Efekt izi" efektleri her zaman altındaki her şeye uygulanır |
| addEffect | efekt | `untilEnd` | **YOK**. Yalnız colorkey (`EditorForm.cs:1318`) ve kopyalanan efektin bayrağı (`TimelineView.Clipboard.cs:231`) | ItemInspector'da "Sona kadar" anahtarı yok; vinyet/gren için kullanıcı kenarı elle sürüklemek zorunda |
| addEffect / setItem | efekt | `durationMs` | KISMEN: zaman çizgisinde kenar sürükleme `TimelineView.Actions.cs:337` (`ResizeCommands` → zarf holdMs) | Sayısal "Süre" kutusu yok; zarf Yükseliş/Tutma/Sönüm kutuları dolaylı yol |
| addEffect | efekt | `index` | KISMEN: zaman çizgisi satır (lane) sürükleme → `moveItem` `TimelineView.Actions.cs:274` | Eklerken değil, ekledikten sonra |
| addEffect | efekt | `track` (hangi effects izi) | ? (yapıştırmada `Clipboard.cs:237` kullanılıyor; ekleme/sürüklemede hedef iz seçimi doğrulanmadı) | |
| addEffect | efekt | `seed` | VAR (dolaylı): ItemInspector → Ortak ayarlar → Gelişmiş → Tohum `ItemInspector.cs:268` | Eklerken verilmez, belgeden türetilir |
| removeItem | efekt/klip/yazı | id | VAR: `EffectListView.cs:393`; Delete → `TimelineView.Actions.cs:21,170` | |
| removeItem | grup (gr_N) | id | **?** — grup seçilip silinebiliyor mu doğrulanmadı; `ungroup` menüsü var | |
| setParam | efekt | sayı parametresi | VAR: ItemInspector → Parametreler (ParamPanel) `ItemInspector.cs:671` | |
| setParam | efekt | renk parametresi | VAR: ColorSwatch `ItemInspector.cs:751` | Damlalık yalnız colorkey `keyColor` için (`EditorForm.cs:1345,1377`) |
| setItem | efekt | startMs | VAR: "Başlangıç" `ItemInspector.cs` (`_start`); zaman çizgisi sürükle `TimelineView.Actions.cs:280` | |
| setItem | efekt | intensity (0–4) | VAR: "Güç" `ItemInspector.cs:266` | Aralık 0–4 sunuluyor ama **49/94 yerleşik efekt** (`BuiltIn\*.sksl`) `clamp(uEnv * uIntensity, 0.0, 1.0)` kullanıyor: 1'in üstü hiçbir şey eklemiyor (zarf tavanı da 1,25). Kaydırıcı kullanıcıya yalan söylüyor. |
| setItem | efekt | mix (0–1) | VAR: "Görünürlük" `ItemInspector.cs:267` | |
| setItem | efekt | seed | VAR (Gelişmiş) `ItemInspector.cs:268` | |
| setItem | efekt | blend | VAR: "Karışım modu" `ItemInspector.cs:270` | "default" = Efektin kendi |
| setItem | efekt | label | VAR: "Etiket" `ItemInspector.cs:278` | |
| setItem | efekt | envelope.attackMs/holdMs/decayMs/curve/attackCurve/holdEndLevel/holdCurve/holdPulse | VAR: ParamPanel zarf (Yükseliş/Tutma/Sönüm, eğri düğmeleri, Tutma sonu, nabız hız/derinlik/şekil) `ParamPanel.cs:95–110, 887+`; yazım `ItemInspector.cs:674` | Zarf tam kapsanıyor |
| setItem | efekt | durationMs / untilEnd (setItem'da) | **YOK** (bkz. addEffect satırları) | |
| applyStyle | efekt | id + style | VAR: Hızlı stiller şeridi `ItemInspector.cs:271` | |
| randomizeParams | efekt | id + seed | VAR: "Rastgele (zar)" `ItemInspector.cs:272` | Tohum her basışta +1; elle tohum girişi yok (küçük) |
| moveItem | efekt | toIndex | VAR: `EffectListView.cs:403`; lane sürükle `TimelineView.Actions.cs:274,279` | |
| placePack | efekt grubu | atMs, items, label, sourcePackId | VAR: Kitaplık → Kombo sürükle `EditorForm.cs:1037` | label/sourcePackId pakete bağlı otomatik |
| setMask | **efekt** | mask (rect/ellipse, x,y,w,h,feather,invert) | **YOK** | Tuval tutamakları efektteki maskeyi *çizer* (`Gizmo\GizmoGeometry.cs:281`) ama maskeyi oluşturan düğme yok; "Maske" kartı yalnız LayerInspector'da (klip) |
| setModulator / removeModulator | efekt | hedefler: intensity, mix, params.* | VAR: ItemInspector → Modülasyon kartı + "Müziğe bağla" `ModulationSection.cs:111–127,377` | Alt ayarlar bkz. A6 |

### A2. Klip / foto (cl_N) — video, görüntü, ses

| Komut / yol | Öğe türü | Argüman ya da alan | Arayüz yolu | Not |
|---|---|---|---|---|
| addMedia + addClip | klip | path/kind/width/height/hasAudio, media, startMs, track | VAR: Medya ekle / sürükle-bırak `MediaAdder.cs:128–129` | Tür/boyut/ses ffprobe'dan otomatik |
| addClip | klip | `inMs` / `outMs` (kaynaktan aralık) | **YOK** (ekleme anında); sonradan kenar sürükleme/trimClip ile | `MediaAdder.cs:123–127` yalnız medya+startMs(+durationMs foto) gönderir |
| moveClip | klip/yazı | startMs, track | VAR: sürükle `TimelineView.Actions.cs:295`; "oynatma kafasına taşı" `:28` | |
| trimClip | klip | inMs, outMs, durationMs(foto), keepContentAnimation | VAR: kenar sürükle `TimelineView.Actions.cs:360,381,390` | Sayısal giriş yok (sürükleme/Q-W) |
| splitAt | klip | id + atMs | VAR: Böl `TimelineView.Actions.cs:211`, bıçak aracı `TimelineView.Tools.cs:41` | |
| setClip | video klibi | speed | VAR: LayerInspector → Hız ve ses → "Hız" `LayerInspector.cs:377` (0,1–10) | |
| setClip | **ses-only klip** | speed | KISMEN: zaman çizgisi menüsü Hız ▸ 0,5/1/1,5/2× `TimelineView.Menus.cs:76,145` | Ses klibini seçince denetçi boş: `LayerInspector` yalnız `Transform != null` klipleri alıyor (`EditorForm.cs:~822`) |
| setClip | video klibi | volume (0–4) | VAR: "Ses" satırı `LayerInspector.cs:378` (0–400 %) | |
| setClip | **ses-only klip** | volume | KISMEN: yalnız "Sessize al / sesi aç" `TimelineView.Menus.cs:168`; iz düzeyi karıştırıcıda `AudioMixerPanel.cs:211` | Klip başına ses kaydırıcısı yok |
| setClip | video klibi | fadeInMs / fadeOutMs | VAR: "Ses giriş/çıkış sönmesi" `LayerInspector.cs:484–485` | |
| setClip | **ses-only klip** | fadeInMs / fadeOutMs | **YOK** | Müzik klibine yumuşak giriş/çıkış arayüzden verilemiyor |
| setClip | klip | blend | VAR: "Karışım modu" `LayerInspector.cs:595` | |
| setTransform | klip | x, y, scale, rotationDeg, opacity | VAR: Temel kartı `LayerInspector.cs:348–352` (+ tuval tutamakları) | |
| setTransform | klip | flipH / flipV | VAR: `LayerInspector.cs:478–479` | |
| setTransform | klip | crop (l,t,r,b) | VAR: "Kırp — sol/üst/sağ/alt" `LayerInspector.cs:367–370` + "Kırp (C)" tuval kipi | |
| setMask | klip | mask rect/ellipse, invert, x,y,w,h,feather, null | VAR: Maske kartı `LayerInspector.cs:387–405, 601–620` + "Maskeyi tuvalde düzenle" | |
| fitClip | klip | mode fit/fill | VAR: Sığdır / Doldur `LayerInspector.cs:480–481` | |
| applyAnimation | klip/foto/üretici | preset fade, slide×4, zoomIn/Out, spin, bounce; kind in/out; durationMs; ease | VAR: Animasyon kartı `LayerInspector.cs:407–430, 631` | Eğri listesi 6 öğe (`EaseNames` :31) — `listCurves` kataloğundaki onlarca eğriden |
| applyAnimation | klip | kenBurns | VAR: "Ken Burns uygula" `LayerInspector.cs:490` | `amount` (1,0–2,0) ve `direction` (in/out) arayüzde **YOK**: hep varsayılan 1,15 / in |
| applyAnimation | yazı | tüm presetler | VAR: aynı kart yazıda da görünür (`LayerInspector.cs:~720 _anim.Shown = kind != Camera`) | Yazının kendi giriş/çıkışı ayrı (A3) |
| setModulator | klip/foto | transform.scale/rotationDeg/opacity/x/y | VAR: LayerInspector → Modülasyon `ModulationSection.cs:134–139` | `speed` ve `volume` motorda da modüle edilemez |
| setClip / klip | üretici klibi | ses/hız alanları | n/a (üreticide yok) | |
| setClip | klip | `inMs/outMs` hız değişince | — | (dolaylı, motor hesaplar) |

### A3. Yazı (tx_N)

| Komut / yol | Öğe türü | Argüman ya da alan | Arayüz yolu | Not |
|---|---|---|---|---|
| addText | yazı | text, startMs, durationMs, track | VAR: "Yazı ekle" `EditorForm.cs:923` | Sabit "Yazı", 2000 ms; `transform/style/words` ekleme anında yok (sonradan düzenlenir) |
| setText | yazı | text | VAR: Metin kutusu `TextInspector.cs:311` | |
| setText | yazı | startMs / durationMs | VAR: zaman çizgisi sürükle `TimelineView.Actions.cs:352` | Sayısal giriş yok |
| setText | yazı | blend | VAR: LayerInspector "Karışım modu" `LayerInspector.cs:595` | |
| setTransform | yazı | x, y, scale | VAR: Konum/Boyut çarpanı `TextInspector.cs:248–250` | Sürüklemede anahtar kuralı yok: bkz. B (Yazı) |
| setTransform | yazı | opacity | VAR: "Karışım ve saydamlık" `LayerInspector.cs:454` | |
| setTransform | yazı | rotationDeg | KISMEN: yalnız tuval "Döndür" tutamağı (`GizmoGeometry.cs:161`); sayısal kutu **YOK** | |
| applyTextStyle | yazı | style adı | VAR: Hazır stiller `TextInspector.cs:252` | |
| setTextStyle | yazı | font (4 yazı tipi) | VAR `TextInspector.cs:254` | |
| setTextStyle | yazı | weight, color, align, case | VAR `TextInspector.cs:255–259` | |
| setTextStyle | yazı | sizePx | KISMEN: 8–400 `TextInspector.cs:206`; motor 4..1000 | |
| setTextStyle | yazı | stroke.widthPx, stroke.color | VAR `TextInspector.cs:261–263` | |
| setTextStyle | yazı | shadow aç/kapa + blurPx | VAR `TextInspector.cs:264–265` | |
| setTextStyle | yazı | shadow.color, opacity, dxPx, dyPx | **YOK** | Gölge hep varsayılan renk/kayma |
| setTextStyle | yazı | box aç/kapa + opacity | VAR `TextInspector.cs:266–267` | |
| setTextStyle | yazı | box.color, paddingPx, radiusPx, perLine | **YOK** | |
| setTextStyle | yazı | maxWidth | **YOK** | Satır kaydırma genişliği ayarlanamıyor |
| setTextStyle | yazı | lineHeight | **YOK** | |
| setTextStyle | yazı | letterSpacingPx | **YOK** | |
| setTextStyle | yazı | in/out {kind, ms} | VAR: Animasyon kartı `TextInspector.cs:269–272` (fade/pop/slide×2/typewriter/wordPop) | |
| setTextStyle | yazı | in/out.curve | **YOK** | |
| setTextStyle | yazı | highlight.color, highlight.scale, upcomingOpacity | VAR `TextInspector.cs:276–278` | |
| setTextStyle | yazı | highlight.box | **YOK** | |
| splitWords | yazı | mode even | VAR: "Kelimelere böl" `TextInspector.cs:318` | |
| splitWords | yazı | mode chars (harf orantılı) | **YOK** | |
| setWord | yazı | index, startMs, durationMs, text | **YOK** | Karaoke zamanlarını inceltmenin arayüz yolu yok (zaman çizgisinde kelime şeridi de yok) |
| importSrt | yazı | path | VAR: "SRT içe aktar…" `TextInspector.cs:334` | `track`, `style`, `words:"even"` arayüzde **YOK** (yeni iz + varsayılan stil, kelime bölme yok) |
| setModulator | yazı | transform.* | VAR: LayerInspector → Modülasyon | |

### A4. Üretici klip (G59)

| Komut / yol | Öğe türü | Argüman ya da alan | Arayüz yolu | Not |
|---|---|---|---|---|
| addGenerator | üretici | generator, startMs, durationMs | VAR: "Üretici ▾" menüsü `EditorForm.cs:885` | startMs = kafa, durationMs sabit 5000 |
| addGenerator | üretici | track, params, blend, seed (ekleme anında) | **YOK** (ekleme anında); sonradan ItemInspector/LayerInspector'dan değişir | |
| setGenerator | üretici | clip + generator | VAR: LayerInspector → Üretici → Tür `LayerInspector.cs:568` | |
| setParam / setItem | üretici öğesi | params, intensity, mix, label, seed | VAR: "Üretici ayarları →" → ItemInspector `LayerInspector.cs:321` | Zarf, blend satırı yok (üreticide yok) |
| setTransform/setMask/setClip.blend/applyAnimation | üretici | — | VAR: LayerInspector Temel/Maske/Animasyon (üretici de gösteriyor) | |
| setModulator | üretici | params.*, intensity, mix | VAR: ItemInspector Modülasyon | |

### A5. Kamera, iz, proje, işaret, grup

| Komut / yol | Öğe türü | Argüman ya da alan | Arayüz yolu | Not |
|---|---|---|---|---|
| setCamera | kamera | x, y, zoom, rotationDeg | VAR: Kamera kipi → "Kamera" kartı `LayerInspector.cs:431–436` + tuval tutamakları | |
| setCamera | kamera | shake.amp, shake.freq, shake.seed | **YOK** | Sarsıntı yalnız modülasyon hedefi `shake.amp` (`ModulationSection.cs:129`) olarak bağlanabiliyor; taban değer ve sıklık elle verilemez |
| setCamera | kamera | sıfırla | VAR: "Kamerayı sıfırla" `LayerInspector.cs:499` | shake'e dokunmaz |
| addTrack | iz | kind video/audio/text/effects | VAR: sağ tık Ekle ▸ `TimelineView.Menus.cs:110–113` | |
| setTrack | iz | muted, solo | VAR: başlık düğmeleri `TimelineView.Actions.cs:423–424`, menü `Menus.cs:128–129` | |
| setTrack | iz | volume (0–2) | VAR: Ses karıştırıcı `AudioMixerPanel.cs:211` | |
| setTrack | iz | locked, hidden | VAR: `TimelineView.Actions.cs:433,439` | |
| removeTrack | iz | id | VAR: `TimelineView.Actions.cs:445` | |
| moveTrack | iz | index | VAR: başlık sürükle `TimelineView.Actions.cs:452` | |
| setMedia | proje | path, fps, süre, boyut | VAR (otomatik): video açma `EditorForm.cs:1532` | Kullanıcı kontrolü yok, gerek de yok |
| setCanvas | proje | width/height veya aspect | KISMEN: yalnız "Yeni proje" tuval seçimi `Projects\ProjectCreator.cs:73`; sonradan Platform ▾ (setPlatform) | Açık projede serbest en/boy ya da 9:16↔16:9 geçişi (platform dışı) yok |
| setCanvas | proje | background (#RRGGBB) | **YOK** | Videonun kaplamadığı yerin rengi hep varsayılan; üretici/plain proje için arka plan rengi yok |
| addMarker | proje | atMs | VAR: `TimelineView.Actions.cs:34` (kısayol `ShortcutMap.cs:36`) | |
| addMarker | proje | label | **YOK** | İşaretlere ad verilemez |
| removeMarker | proje | id | VAR: işarete çift tık `TimelineView.Mouse.cs:214` | |
| groupItems | grup | ids, label | VAR: `TimelineView.Actions.cs:237` | |
| ungroup | grup | id | VAR: `TimelineView.Actions.cs:252` | |

### A6. Modülatör alt ayarları (setModulator / removeModulator / clearModulators)

| Komut / yol | Öğe türü | Argüman ya da alan | Arayüz yolu | Not |
|---|---|---|---|---|
| setModulator | efekt/klip/yazı/üretici/kamera | target + source (beat/level/lfo/noise) + amount | VAR: "Bağla ▾" satırı + Miktar `ModulationSection.cs:239,340–376` | Hedef kapsamı motorla aynı (efekt: params/intensity/mix; klip/yazı: transform.*; kamera: zoom/x/y/rotationDeg/shake.amp) |
| setModulator | — | beat.decayMs | VAR: "Sönüm" `ModulationSection.cs:250` | |
| setModulator | — | beat.curve, beat.every, beat.accentsOnly, beat.useStrength, beat.media | **YOK** | Eski değerleri *korur* (`:371–375`) ama değiştirilemez |
| setModulator | — | level.band | VAR (ses bandı kutusu `:243`) | |
| setModulator | — | level.smoothMs, level.media | **YOK** | |
| setModulator | — | lfo.hz | VAR `:251` | |
| setModulator | — | lfo.shape (sine/triangle/square/saw), lfo.phase | **YOK** | LFO hep sine |
| setModulator | — | noise.hz | VAR `:252` | |
| setModulator | — | noise.seed | **YOK** | |
| removeModulator | — | id + target | VAR: "Bağlantıyı kaldır" `ModulationSection.cs:327` | |
| clearModulators | — | id | **YOK** | Tek tek kaldırılır; toplu temizleme yok |

### A7. Niyet komutları (vuruş / sessizlik / platform)

| Komut / yol | Öğe türü | Argüman ya da alan | Arayüz yolu | Not |
|---|---|---|---|---|
| placeOnBeats | proje | preset (seçili efektin ayarları), every 1/2/4, minStrength (güçlü), fromMs/toMs (seçili klipler) | VAR: ♪ Vuruşlar ▾ → "Seçili efekti her vuruşa koy…" `BeatsToolbar.cs:219–243`, `BeatDialogs.cs:31` | |
| placeOnBeats | proje | accentsOnly, offsetMs, intensityByStrength, media, minConfidence | **YOK** | Önceden vuruşa -40 ms ofset sabit; ofset ayarlanamaz |
| placeOnBeats | proje | pack (paketi her vuruşa) / effect (listeden) | **YOK** | Yalnız zaten zincirde seçili efekt kullanılabiliyor |
| alignToBeats | proje | ids, edge=start | VAR: "Seçili klipleri vuruşa hizala" `BeatsToolbar.cs:267` | |
| alignToBeats | proje | edge=end, track, maxShiftMs, media | **YOK** | |
| cutSilences | proje | media (+ planlama önizlemesi/onay) | VAR: "Sessiz yerleri kes…" `BeatsToolbar.cs:271–288` | dryRun'ın karşılığı onay diyaloğu |
| cutSilences | proje | thresholdDb, minMs, paddingMs, ripple=false, clip | **YOK** | −35 dB / 400 ms / 120 ms sabit (`BeatsToolbar.cs:277`) |
| setPlatform | proje | preset (hepsi), fit=fill | VAR: Platform ▾ `BeatsToolbar.cs:87,292`; "Klipleri tuvale doldur" | |
| setPlatform | proje | fit=fit (sığdır) | **YOK** | Yalnız fill ya da none |

### A8. Geçişler (G53)

| Komut / yol | Öğe türü | Argüman ya da alan | Arayüz yolu | Not |
|---|---|---|---|---|
| addTransition | geçiş | fromClip+toClip, transition | VAR: geçiş kartını kesmeye sürükle `TimelineView.Transitions.cs:455` | |
| addTransition | geçiş | track+atMs; durationMs/params/align (eklerken) | **YOK** (eklerken); sonra TransitionInspector ile değişir | |
| setTransition | geçiş | transition | VAR: "Geçişi değiştir…" `TimelineView.Transitions.cs:364` | |
| setTransition | geçiş | durationMs | VAR: TransitionInspector "Süre" `TransitionInspector.cs:~70`; kenar sürükle `TimelineView.Transitions.cs:318` | |
| setTransition | geçiş | align | VAR: `TransitionInspector.cs:73–77` | |
| setTransition | geçiş | params | VAR: `TransitionInspector.cs:78–83` | |
| removeTransition | geçiş | id | VAR: `TimelineView.Transitions.cs:369` | |
| setTransitionAll | geçiş | track + transition + dur + align + params | VAR: "Bu izdeki tüm kesmelere uygula" `TimelineView.Transitions.cs:377` | |

### A9. Doğrudan komut yüzü
| Komut | Not |
|---|---|
| (hepsi) | **Komut kutusu** (`Editor\History\CommandBox.cs`): `ad {json}` ya da JSON/Batch yazarak her komut çalışır; yani aşağıdaki "YOK" listesi *görsel* eksiktir, işlev eksiği değil. |

---

## B. Keyframe'lenebilir yollar ve ◆ yolu

Genel yollar (öğe türünden bağımsız): satır başına **◀ ◆ ▶** yalnız LayerInspector'daki satırlarda var (`LayerInspector.cs:AddRow`, `ToggleKey` :652). Genel **K** düğmesi / kısayolu (`TimelineView.Tools.cs:100,128`, `EditorForm.cs:239`) seçili tek öğeye *tüm yollar için birden* anahtar koyar (efekt: yalnız `intensity`; görüntü/yazı: 5 dönüşüm yolu; ses klibi: `volume`). **Otomatik keyframe** düğmesi (`EditorForm.cs:229`) açıkken kaydırıcı/tuval sürüklemesi `PropertyEdit` ile anahtar yazar.

| Komut / yol | Öğe türü | Argüman ya da alan | Arayüz yolu | Not |
|---|---|---|---|---|
| `intensity` | efekt | 0–4 | KISMEN: yalnız **K** (`Tools.cs:102`) ve Otomatik keyframe (`ItemInspector.cs:268`→PropertyEdit); satır ◆ **YOK** | Güç kaydırıcısında ◆ yok |
| `mix` | efekt | 0–1 | **YOK** satır ◆ ve K da eklemiyor; yalnız Otomatik keyframe ile | |
| `params.<ad>` | efekt | efekt tanımı aralığı | KISMEN: yalnız Otomatik keyframe `ItemInspector.cs:668`; satır ◆ **YOK**, ◀▶ gezinti **YOK**, K eklemez | Keyframe'i olan parametreyi ekranda görmek için yalnız zaman çizgisi elmasları |
| `params.<ad>` | üretici | efekt tanımı aralığı | KISMEN: aynı (Otomatik keyframe) | |
| `mask.x/y/w/h/feather` | efekt | | **YOK** (efektte maske yok) | |
| `transform.x` / `.y` / `.scale` / `.rotationDeg` / `.opacity` | klip/foto/üretici | | VAR: ◀◆▶ `LayerInspector.cs:348–352`; K; Otomatik keyframe + tuval | |
| `transform.crop.l/t/r/b` | klip/foto/üretici | 0–0,95 | VAR: ◀◆▶ `LayerInspector.cs:367–370` | |
| `volume` | video klibi | 0–4 | VAR: ◀◆▶ `LayerInspector.cs:378` | |
| `volume` | ses-only klip | | KISMEN: yalnız K (`Tools.cs:104`) | Denetçi yok |
| `speed` | video klibi | 0,1–10 | VAR: ◀◆▶ `LayerInspector.cs:377` | |
| `mask.x/y/w/h/feather` | klip/foto/üretici | | VAR: ◀◆▶ `LayerInspector.cs:393–397` (maske varken görünür) | |
| `transform.x` / `.y` / `.scale` | yazı | | KISMEN: TextInspector kaydırıcılarında ◆ **YOK** (`TextInspector.cs:248–250`, doğrudan `setTransform`); K ve Otomatik keyframe+tuval var | Anahtarlı alanı kaydırıcıyla düzenleme davranışı **?** (TextInspector PropertyEdit kullanmıyor) |
| `transform.rotationDeg` | yazı | | KISMEN: yalnız K / tuval Döndür tutamağı + Otomatik; sayısal kutu ve ◆ **YOK** | |
| `transform.opacity` | yazı | | VAR: ◀◆▶ `LayerInspector.cs:454` | |
| `x`, `y`, `zoom`, `rotationDeg` | kamera | | VAR: ◀◆▶ `LayerInspector.cs:433–436` | K kamerada çalışmaz (kamera öğe değil) |
| `shake.amp`, `shake.freq` | kamera | 0–1, 0–60 | **YOK** | Satır da yok, Otomatik keyframe de yok |
| setKeyframe `ease` (sonraki parça eğrisi) | hepsi | listCurves | **YOK** | Anahtar hep `linear`; yalnız yapıştırma eğriyi kopyalar (`TimelineView.Clipboard.cs:138`); elmas ipucu eğriyi *gösterir* (`Layout.cs:473`) |
| removeKeyframe | hepsi | | VAR: satır ◆ (LayerInspector `:663`), K, seçili elmas + Delete `TimelineView.Actions.cs:161` | |
| moveKeyframe | hepsi | fromMs→toMs | VAR: elmas sürükle `TimelineView.Actions.cs:411` | `path` ile *tek yol* taşıma **YOK** (hep o andaki tüm yollar) |
| clearKeyframes | hepsi | id+path | **YOK** | Alanın tüm anahtarlarını silen düğme yok (tek tek ◆ ya da elmas seç+Delete) |
| setKeyframe | hepsi | değer yazma | VAR: `PropertyEdit` kuralı (anahtar varsa kafadaki güncellenir) `LayerInspector.cs:525` | |

---

## C. Özet

**Sayım** (A ve B tablolarındaki satırlar; `n/a`/bilgi satırları ve A9 hariç; KISMEN satırları "VAR" tarafında sayıldı):

Toplam **147** yetenek satırı (A1–A8 + B; bilgi satırları hariç). Bir satır bazen birkaç yakın argümanı birleştirir (ör. x/y/scale), bu yüzden sayı "yaklaşık kontrol sayısı"dır, kesin argüman sayısı değil.

| Durum | Satır |
|---|---|
| Arayüzde var (VAR) | 97 |
| Arayüzde kısmen var (KISMEN) | 13 |
| **YOK** | 35 |
| Emin değil (?) | 2 |

Yani ≈ %75'i (110/147) arayüzden erişilebilir; 35 yetenek yalnız komut kutusu / vfxcli / MCP ile kullanılabilir. YOK'ların dağılımı: yazı stili 9, keyframe 5 (◆ eksikleri + ease + clearKeyframes), modülatör 5, niyet komutu 5, efekt 4, klip/ses 2, kamera/proje/işaret 3, üretici 1, geçiş 1.

Doğrulanan bilinen örnekler: `setMask` klipte VAR / efektte YOK; `setKeyframe params.*` yalnız Otomatik keyframe (satır ◆ YOK); `intensity` 0–4 sunuluyor, ama 49/94 yerleşik shader `clamp(uEnv * uIntensity, 0.0, 1.0)` yaptığı için 1'de doyuyor; efektte `untilEnd` yalnız "Arka planı kaldır" (colorkey) ve yapıştırma kopyasında kullanılıyor.

Bu taramada çıkan ek bulgular: ses-only klipte denetçi tamamen boş (volume/fade/hız kutuları yok); `setWord` hiçbir yerden çağrılmıyor; efektte ◆ yalnız K kısayolunda (ve yalnız `intensity` için); yazı panelinin konum/boyut kaydırıcıları anahtar kuralını (PropertyEdit) kullanmıyor.

### Öncelik: D9 aday listesi (kullanıcının en çok arayacağı önce)

1. **Efektte "Sona kadar" + sayısal Süre** — `ItemInspector.cs` Ortak ayarlar'a "Sona kadar" `ToggleSwitch` (`untilEnd`) ve "Süre" `ScrubSlider` (`durationMs`) ekle; ikisi `setItem` gönderir (vinyet/gren/renk-gradingi tüm videoya tek tıkla).
2. **Efekt parametrelerine/Güç/Görünürlük'e ◀◆▶** — `ItemInspector.cs` + `Presets\ParamPanel.cs` satırlarına LayerInspector'daki `KeyLine`/`EditStripButton` kalıbını taşı (`setKeyframe`/`removeKeyframe`, `PropertyEdit`); efekt animasyonunun asıl yolu bu.
3. **Güç (intensity) aralığını gerçekle hizala** — `ItemInspector.cs:~140` `_intensity.Maximum`'u 1'e (ya da efekte göre `@intensityMax`) çek ya da doyan 49 shader'ı `uEnv * uIntensity` kısıtından kurtar (`Effects\BuiltIn\*.sksl`); şu an 1 üstü kaydırıcı ölü.
4. **Klibe efekt ekleme (clip-scope addEffect)** — Efekt listesi/kitaplık menüsüne "Seçili klibe ekle" yolu: `EffectListView.cs` + `EditorForm.cs:1018` drop'unda hedef klip varsa `addEffect {clip}`; bugün yalnız "Arka planı kaldır" bunu kullanıyor.
5. **Keyframe eğrisi seçimi** — `TimelineView.Mouse.cs` elmas sağ-tık menüsü (ya da LayerInspector ◆ yanına ▾) ile `setKeyframe` `ease` değiştir (listCurves'tan; eğri galerisi `ParamPanel.CurveButton` yeniden kullanılır).
6. **Efekte maske** — `ItemInspector.cs`'ye LayerInspector Maske kartının kopyası (Şekil/Ters/Yumuşaklık + "Maskeyi tuvalde düzenle", mask.* satırları ◆'lı) → `setMask` efekt id'siyle; tuval tutamakları zaten hazır (`GizmoGeometry.cs:281`).
7. **Ses klibi denetçisi** — `LayerInspector.cs` + `EditorForm.cs:~822` `layerId` koşulunu ses-only klipleri de kapsayacak şekilde genişlet: Hız ve ses kartı (volume ◆, hız, fadeIn/Out) → `setClip`.
8. **Kamera sarsıntısı satırları** — `LayerInspector.cs` Kamera kartına "Sarsıntı genliği / sıklığı / tohum" ScrubSlider'ları (`shake.amp` `shake.freq` ◆'lı, tohum `setCamera shake.seed`).
9. **Yazı stili eksik alanları** — `TextInspector.cs`'ye: `maxWidth`, `lineHeight`, `letterSpacingPx`, gölge rengi/opaklık/dx/dy, kutu rengi/padding/radius, in/out eğrisi, `highlight.box` (hepsi `setTextStyle` yaması).
10. **Kelime zamanlarını düzenleme (`setWord`)** — `TextInspector.cs` "Kelime kelime altyazı" kartına kelime listesi (metin + başlangıç + süre kutuları) ya da zaman çizgisinde kelime şeridi; `splitWords chars` seçeneği de aynı karta.
11. **Yazı konum/boyut/dönme ◆ + Döndürme kutusu** — `TextInspector.cs` x/y/scale satırlarını `PropertyEdit`+`KeyLine` ile LayerInspector kalıbına geçir, `rotationDeg` satırı ekle (anahtarlı alanda doğrudan `setTransform`'un hata vermesi riski de kalkar).
12. **Modülatör ayrıntıları** — `ModulationSection.cs`: LFO şekli + evre, gürültü tohumu, vuruş `every/accentsOnly/useStrength/curve`, ses `smoothMs`, `media` seçimi (aynı `Send` birleştirme kalıbı, `:371`); "Hepsini kaldır" düğmesi (`clearModulators`).
13. **Tuval arka plan rengi + serbest boyut** — `EditorForm.cs`/`ProjectDialogs.cs`'ye "Tuval" menüsü: `setCanvas` background renk (ColorSwatch) ve en/boy (aspect 9:16/16:9/1:1/4:5 + özel).
14. **Vuruş/sessizlik komutlarının ayarları** — `BeatDialogs.cs` `AskPlace`'e ofset (ms), "yalnız vurgulu", "güce göre şiddet"; `ConfirmCut`'a eşik dB / min ms / pay / ripple; `alignToBeats` için başlangıç/bitiş seçici (`BeatsToolbar.cs:243,267,288`).
15. **Ken Burns miktarı/yönü** — `LayerInspector.cs` Animasyon kartına `amount` ScrubSlider (1,0–2,0) ve yön (in/out) kutusu → `applyAnimation` `amount`/`direction`.
16. **Animasyon eğri listesini genişlet** — `LayerInspector.cs:31` `EaseNames/EaseLabels`'ı `listCurves` kataloğundan doldur (CurveButton galerisi).
17. **`clearKeyframes` + yol bazlı keyframe taşıma** — LayerInspector satır ◆ sağ-tık "Bu alanın tüm anahtarlarını sil" (`clearKeyframes`); elmas sürüklemede Alt = yalnız o yol (`moveKeyframe path`).
18. **İşaret (marker) adı** — `TimelineView.Actions.cs:34` işaret eklerken/çift tıkta ad girişi, `addMarker label`; çizgide etiket çizimi `TimelineView.Paint.cs`.
19. **Eklerken seçenekler: üretici / ses klibi / SRT** — `EditorForm.cs:885` üretici eklemede süre + iz; `MediaAdder.cs:123` addClip `inMs/outMs`; `TextInspector.cs:334` SRT içe aktarmada "kelimelere böl" ve stil seçimi (`importSrt words/style/track`).
20. **Platform "sığdır" modu** — `BeatsToolbar.cs:93` "Klipleri tuvale doldur" onay kutusunu üç konumlu (Dokunma / Doldur / Sığdır) yap → `setPlatform fit`.
21. **addTransition atMs yolu** — `TimelineView.Transitions.cs` "Playhead'deki kesmeye geçiş ekle" komutu (`track+atMs`) ve eklerken süre/hizalama (kısayol).
22. **Efektte grup silme / grup seçimi** — `TimelineView.Actions.cs` grup (gr_N) seçilebilir/silinebilir olsun (şu an **?**).

> Madde 1–7 "kullanıcı gerçekten arar": efekt süresi ve animasyonu, ses klibi, ve boş inspector. 8–12 ince ayar. 13–22 komut kutusuyla zaten gidilebilen uç özellikler.
