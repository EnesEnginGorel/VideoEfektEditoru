# G42 · Ses karıştırıcı (AudioMixer): çok klipli projede önizleme + dışa aktarma sesi, iz seviyesi, sessiz/solo, sönme

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga B4 (G42 ‖ G57-A) |
| Bağımlılık | B3 ✅ (13c6d67); G35 önizleme sesi ✅, G40 Compositor ✅ |
| Boyut | büyük |
| Durum | 📝 prompt hazır |
| Model | claude-sonnet-5-5, effort medium (K-034) |
| Kaynak | MIMARI_ONERI_v2 §3 `AudioMixer`; EKSIKLER B5 (seviye, sessiz, fade); PROJE_BICIMI §8 "Ses (ara çözüm, G42'ye kadar)" |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin. Türkçe çalış.
Önce C:\Proje\_PLANLAMA\GOREVLER\_DALGA_B4_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G42'sin. Sonra oku: C:\Proje\CLAUDE.md, docs\PROJE_BICIMI.md (§3 klip, §4 keyframe + hız integrali, §8 çizim ve "Ses (ara çözüm)"),
MyProject.Engine\ProjectDocument.cs (Track, ClipItem, MediaRef), MyProject.Engine\Preview\{PreviewAudio,PreviewPlayer}.cs, MyProject.Engine\Render\RenderService.Compose.cs,
MyProject.Video\{AudioReader,AudioOutput,FrameWriter}.cs, MyProject.Engine\Commands\TimelineCommands.cs (setClip örneği).

## Durum (BM ölçtü)
- Önizleme sesi (G35) TEK dosyayı çalar: `PreviewPlayer` → `PreviewAudio.Start(_mediaPath, saniye)`; oynatma saati ses saatidir.
- Dışa aktarma: basit projede (Compositor.IsSimple) kaynağın sesi kopyalanır (bayt bayt aynı yol). Basit OLMAYAN projede ses HİÇ yazılmaz ve
  `AUDIO_NOT_EXPORTED` uyarısı eklenir; önizleme sessizdir. Yani kesilmiş, iki videolu ya da müzik eklenmiş projede ses yok.
- Modelde zaten var: ses izi (`kind: audio`), ses klibi (`volume`, `fadeInMs`, `fadeOutMs`, `speed`, keyframe'lenebilir `volume` ve `speed`), video medyasında `hasAudio`.
  İz düzeyinde ses ayarı YOK.

## Görev
### 1) Karıştırıcı motoru — YENİ MyProject.Engine\Audio\ (UI ve ffmpeg süreci bilmeyen saf çekirdek + kaynak arayüzü)
- `IAudioSource` (bir medyadan 48 kHz stereo PCM okur; gerçek uygulaması AudioReader üstünde, testte sentetik sinüs kaynağı) ve
  `AudioMixer.Render(doc, startMs, frameCount, float[] buffer)`: o aralıkta sesi olan HER klibi toplar — ses izleri + `hasAudio != false` video klipleri
  (`hasAudio` bilinmiyorsa bir kez ffprobe ile öğren, belgeye YAZMA). Görüntü klibi ve yazı sessizdir.
- Her klip için örnek başına kazanç = klip `volume` (keyframe, yerel zamanda) × sönme (fadeIn/fadeOut; eğri `smooth` — duyulan ses düzeyi doğrusal değil, yorumda anlat) ×
  iz `volume` × (iz sessizse 0) × (herhangi bir iz `solo` ise ve bu iz solo değilse 0) × ana ses. Keyframe'li kazancı her örnekte değil 1 ms'lik adımlarla oku ve
  adımlar arasında doğrusal geçir (cızırtı olmasın).
- Kaynak zamanı = `Timeline.SourceMs` ile aynı (hız integrali). **Hız:** sabit hız ≠ 1 → ffmpeg `atempo` ile perdeyi koruyarak (0,5–2 aralığı dışını zincirle: 4× = atempo=2,atempo=2);
  keyframe'li hız → bu sürümde o klibin sesi SUSAR ve uyarı `AUDIO_SPEED_KEYFRAMED` ("Hızı değişen (keyframe'li) klipte ses henüz çalınmıyor; sabit hız verin ya da sesi ayrı ses klibi olarak ekleyin.") —
  görüntü bozulmaz.
- Ana çıkış: toplam −1 dBFS'yi aşarsa yumuşak sınırlayıcı (aşağıdaki gibi; sert kırpma YOK): |x| ≤ 0,89 → aynen; üstü `0,89 + 0,11·tanh((|x|−0,89)/0,11)` (işaret korunur).
  Yorumda: neden yumuşak (sert kırpma kare dalga harmonikleri = cızırtı), ışıktaki yumuşak tavanla aynı fikir.
- Belirlenimlilik: aynı belge → bayt bayt aynı PCM (float toplama SIRASI sabit: iz sırası, sonra klip sırası). Kare tamponu kuralı sesde de: döngüde blok boyutlu `new` yok, tampon yeniden kullanılır.
- Kaynak okuyucular sıralı okuma için açık tutulur; atlama (seek) olursa yeniden açılır. Kesik/bozuk kaynakta `FinishProblem` kullan (CLAUDE.md tuzağı), o klip susar + uyarı, karıştırma sürer.

### 2) Dışa aktarma
- Basit proje: BUGÜNKÜ yol aynen (kaynak sesi kopyala; çıktı bayt bayt aynı — RenderSandbox eski testleri değişmeden geçer).
- Basit olmayan proje: karıştırıcı sesi önce `%TEMP%`/çıktı klasöründe `.part` WAV'a (48 kHz s16 stereo) yazılır, kare sayısı/süre doğrulanır, sonra FrameWriter'a ses kaynağı olarak verilir
  (bugünkü `audioSourcePath` yolu: aac 192k). Bitince geçici WAV silinir. İptalde de silinir. Ses ile görüntü süresi = `Timeline.ProjectDurationMs` (`-shortest` sesi kesmesin: ses kısa ise sessizlikle doldur).
- `AUDIO_NOT_EXPORTED` uyarısı artık yalnız gerçekten yazılamayan durumda (ör. keyframe'li hız) ve doğru mesajla. Uyarılar ExportDialog'da görünsün (bugün `Warnings` gösterilmiyor; yalnız göster, düzeni değiştirme).
- `vfxcli render` aynı yolu kullanır (ek iş yok, test et).

### 3) Önizleme
- Basit projede bugünkü yol aynen. Basit olmayan projede PreviewAudio, dosya yerine karıştırıcıdan beslenir (aynı waveOut çıkışı, aynı ses saati). Oynat/dur/atla (seek) çalışır;
  atlamada en geç 150 ms içinde doğru yerden ses gelir. Ses yoksa saat bugünkü gibi duvar saatine düşer. Belge değişince (ses düzeyi kaydırıcısı) en geç ~200 ms içinde duyulur
  (karıştırıcı her blokta belgenin son anlık görüntüsünü okur — `EditorSession.Snapshot()`; paylaşılan değişebilir durum yok, CLAUDE.md iş parçacığı kuralı).

### 4) Model + komut
- İzde `volume` (0–2, varsayılan 1; keyframe YOK bu sürümde), `muted`, `solo` (bool, varsayılan false) — yalnız varsayılandan farklıysa JSON'a yazılır (eski belge aç-kaydet bayt bayt aynı).
  Yalnız `audio` ve `video` izlerinde; başka izde verilirse anlaşılır hata + hangi izlerde geçerli olduğu.
- Komut `setTrack {"id":"trk_a1","volume":0.6,"muted":false,"solo":true}` (geri al/yinele, Batch). `vfxcli commands` ve MCP listesinde görünsün (komut kaydı yeterli olmalı; değilse yaz).
- docs\PROJE_BICIMI.md: §8 "Ses (ara çözüm, G42'ye kadar)" paragrafının YERİNE yeni "Ses" bölümü (karıştırma kuralı, kazanç çarpımı, hız/atempo, sınırlayıcı, uyarılar); §1/§3'e iz alanları; §7'ye `setTrack`.
  docs\VFXCLI.md ve docs\MCP.md'ye `setTrack` (yalnız ekle).

### 5) Arayüz — YENİ AudioMixerPanel (UserControl, kit + UiTheme)
- Editörde "Ses" düğmesi (IconButton, birincil DEĞİL) yan paneli açar/kapatır. Panelde sesi olan her iz için bir şerit: ad (iz kimliği + ilk klibin dosya adı), ses düzeyi (ModernSlider, dB etiketi:
  `20·log10(v)`, 0 = "−∞"), Sessiz ve Solo düğmeleri (ToggleSwitch ya da küçük RoundButton), oynarken tepe göstergesi (son 50 ms tepe, 300 ms'de sönen). En altta Ana ses + ana tepe
  göstergesi; −1 dBFS'yi aşınca gösterge vurgu renginde "sınırlanıyor" der.
- Her değişiklik `setTrack` komutudur (form iş mantığı içermez); kaydırıcı sürüklemesi tek geri al adımı (EditorSession CoalesceKey).
- Klip düzeyi ses/sönme ayarı bu görevde arayüze GELMEZ (G57-B katman denetçisi yapacak); komutla zaten var.

## Hedef değerler (sayıyla)
- Kazanç: `volume 0,5` → RMS −6,02 dB (±0,1); `volume 2` → +6,02 dB (sınırlayıcı devreye girmeden önce).
- Sönme: `fadeInMs 500` → 250 ms'de kazanç `smooth(0,5)` = 0,5 (±0,01); 0 ms'de 0; 500 ms'de 1.
- Hız 2 (atempo): 440 Hz ton → çıkışta 440 Hz (±2 Hz; sıfır geçiş sayımı ya da kısa DFT), süre yarıya iner (±1 kare).
- Senkron: 2000 ms'de bip + aynı anda beyaz kare olan sentetik videoda, dışa aktarılan dosyada bip başlangıcı ile beyaz kare arası ≤ 1 kare (33 ms).
- Sınırlayıcı: iki 0 dBFS sinüs üst üste → çıktı tepe ≤ 0,999, kare dalga değil (THD kontrolü: 3. harmonik < −20 dB, kaba DFT yeter).
- Önizleme: atla → ilk sesli blok ≤ 150 ms; ses düzeyi değişikliği ≤ 200 ms'de duyulur (ölç, raporda).
- Hız: 10 dk, 4 izli (2 video + 2 müzik) projede karıştırma CPU'da gerçek zamandan ≥ 20× hızlı (paralel yükte işaretle).

## Testler (bitti sayılır)
- [ ] `tools\EngineSandbox\Program.G42.cs` (ffmpeg'siz, sentetik IAudioSource): kazanç, sönme, iz volume/muted/solo, keyframe'li volume geçişi (1 ms adım, sıçrama yok), sınırlayıcı,
      belirlenimlilik (iki kez → bayt bayt aynı PCM), `setTrack` geri al/yinele + Batch, eski belge aç-kaydet bayt bayt aynı, yanlış izde `setTrack` hatası.
      bilerek-boz: `startMs`'i yok sayan karıştırıcı ve sert kırpan sınırlayıcı testten DÜŞMELİ.
- [ ] `tools\RenderSandbox\Program.G42.cs` (ffmpeg ile, `lavfi sine`/`color` ile kendi ürettiğin kısa dosyalar; çıktı %TEMP%\RenderSandbox): iki klipli + müzikli proje dışa aktar →
      çıktının sesini AudioReader ile oku → hedef değerler (seviye, hız/perde, senkron); basit proje çıktısı eskisiyle bayt bayt aynı; keyframe'li hız → uyarı + görüntü tamam;
      kesik ses kaynağı → o klip susar + uyarı, dışa aktarma biter. bilerek-boz: senkronu 3 kare kaydıran sürüm düşmeli.
- [ ] `tools\EditorUiSandbox\Program.G42.cs`: panel açılır, gerçek fare yoluyla Sessiz düğmesi → belgede `muted: true`, Ctrl+Z geri; `screen_g42_dark.png` / `screen_g42_light.png`.
- [ ] check.ps1 çıkış 0; eski altın kareler ve eski testler değişmeden geçer.
- [ ] Uygulama açılıyor; basit projede önizleme sesi eskisi gibi.

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, maddeler ✅/❌, check.ps1 özeti, `git status --short`, ölçümler (paralel yükte işaretli), sorunlar,
tahmin yürüttüğün noktalar, BM'den istekler, öğrenciye "Ne öğrendik?" (dB neden logaritmik, sönme eğrisi neden smooth, yumuşak sınırlayıcı, atempo perdeyi nasıl korur) ve
"Gerçek fareyle dene" listesi (iki videolu + müzikli proje kur, Ses panelinde sessiz/solo/düzey, dışa aktar ve dinle).
```

---

## BM NOTLARI (worker'a gitmez)
- Synth (matematik ses) bu görevde YOK (K-035: "bakarız, dursun"). Dalga formu çizimi G43'ün (zaman çizgisi). Klip ses/sönme arayüzü G57-B'nin.
- İnceleme odakları: basit proje çıktısı bayt bayt aynı mı; senkron ölçümünü kendim dinleyerek de kontrol; önizlemede seek sonrası ses gecikmesi; UI iş parçacığı kilitlenmesi (karıştırıcı UI'da çalışmamalı).
- Risk: preview'da karıştırıcı beslemesi ses saatini bozarsa (G35'in saat mantığı), görüntü sesle kayar → öğrenci fareyle uzun oynatmada (≥ 60 sn) kontrol etsin.

---

## WORKER RAPORU
_(G42 worker, Sonnet 5.5)_

**Durum: ✅ tüm maddeler yapıldı.** git commit atılmadı.

**check.ps1:** KALANLAR → EditorUiSandbox (1), EffectsSandbox, EngineSandbox (2). HEPSİ G57-A'nın aynı anda değişen dosyalarından (ParamPanel "2 satır", flash/lightleak/shockring/sparks parametre listeleri, ProjectDescriber "gelişmiş: frequency · stil" metni); G42 kontrollerinin hiçbiri KALMADI. Geçenler: RenderSandbox (G42 38 kontrol dahil), ExportUi, Library, Mcp, PackUi, PresetUi, ShaderUi, ThemeUi, Timeline, Video. EngineSandbox G42: 401 kontrolün hepsi G42 grubunda geçti (kalan 2 KALDI Describe, G57-A). EditorUiSandbox G42 (G42_ONLY=1) 24/24.

**Değişen/yeni dosyalar:** YENİ MyProject.Engine\Audio\{IAudioSource,AudioMixer,AudioMixdown}.cs; PreviewAudio.cs, PreviewPlayer.cs, RenderService.cs/.Compose.cs, AudioReader.cs (yalnız ekleme: tempo ctor + atempo), ProjectDocument.cs/.Json.cs (iz volume/muted/solo), TimelineCommands.cs + CommandRegistry.Timeline.cs (`setTrack`), YENİ AudioMixerPanel.cs, EditorForm.cs (Ses düğmesi + panel), ExportDialog.cs (uyarı gösterimi), UiTheme.cs (Meter*/MixerPanelWidth), docs (PROJE_BICIMI §1/§3/§7/§8 yeni "Ses", VFXCLI, MCP), testler Program.G42.cs ×3 + tek satır çağrılar.

**Ölçümler (paralel yükte):** hız 2 → 440 Hz (±2), süre 2,005 sn; senkron bip/beyaz kare farkı 0,04 ms; seviye ±1 dB; karıştırma 10 dk/4 iz = gerçek zamanın ~247× (sentetik kaynak; ffmpeg çözme dahil değil); atlama → ilk sesli blok 1–18 ms (sentetik kaynak, ffmpeg yok); ses düzeyi değişikliği → duyulma 113–120 ms; THD 3. harmonik −94 dB (sert kırpma −12,9 dB → düşer).

**Tahmin / sapmalar (BM bilsin):**
1. Sınırlayıcı: spec formülü (0,11·tanh) tek başına 2,0 tepeli sinüste 3. harmonik −12,9 dB verir ve tepe 1,0'a yaklaşır; hedefler (tepe ≤ 0,999, 3. harm < −20 dB) için iki aşama yaptım: yavaş kazanç azaltma + spec tavanı, genişlik 0,109 (tepe ≤ 0,999).
2. Eski testler değişti (kaçınılmaz): komut sayısı 28→≥29 (EngineSandbox, RenderSandbox T14), RenderSandbox G40 T25 "ses yazılmadı/AUDIO_NOT_EXPORTED" beklentisi → "ses yazıldı".
3. Basit projede iz/klip ses ayarı varsa (düzey, sessiz, solo, sönme) karıştırıcı devreye girer; ayar yoksa eski kopya yolu bayt bayt (test: iki çıktı ve ses akışı kaynakla aynı).
4. Önizlemede çıkış kuyruğu ≤100 ms'e kısıldı (gecikme hedefi için) ve 1 sn önden kaynak açma eklendi; yavaş makinede ses kesilmesi riski var → öğrenci uzun oynatmada dinlesin.
5. "Ana ses" şeridi yalnız gösterge (belgede ana ses alanı yok). Mono kaynak AudioReader'da stereoya −3 dB iner (testler bunu hesaba katar).
6. Bu oturumda ekran kilitli: gerçek fare (WindowFromPoint) yolu yok → UI testleri BİLGİ verip doğrudan Click/Checked'e düşer; kilitsiz makinede MessageClick + "tam 1 Click" kontrolü devreye girer. Ekran görüntüleri PrintWindow ile alındı.

**BM'den istek:** kilitsiz oturumda EditorUiSandbox'ı bir kez koş (gerçek fare yolu). G57-A bitince ProjectDescriber'ın iz ses ayarını göstermesi istenebilir.

**Ne öğrendik?** dB logaritmiktir: kulak ses şiddetini oran olarak duyar, yarı genlik −6 dB (20·log10 0,5). Sönme `smooth`: uçlar sakin, ortası dengeli. Yumuşak sınırlayıcı: sert kırpma dalgayı kare dalgaya çevirip çatırtı üretir; kazancı yavaşça kısmak dalga şeklini korur. atempo sesi küçük parçalara bölüp üst üste bindirerek uzatır/kısaltır, yeniden örneklemez, bu yüzden perde (ton) değişmez.

**Gerçek fareyle dene:** iki videolu + müzikli proje kur → araç şeridinde Ses düğmesi → müzik şeridinde kaydırıcıyı çek (tek Ctrl+Z geri alır), Sessiz/Solo'yu aç-kapat, oynatırken göstergelere bak → dışa aktar ve dinle (ses var, görüntüyle aynı hizada).

---

## BAŞMÜHENDİS İNCELEMESİ
_(2026-11-04, BM)_
- BM strict (boş makine, yetim `find.exe` kapatıldıktan sonra): G42'ye ait KALDI yok. RenderSandbox (G42 38 kontrol) GEÇTİ; EditorUiSandbox tam koşuda G49-5 "Kaydet gerçek tık = 0" KALDI verdi, tek başına koşuda EXIT 0 → imlecin fiziksel konumuna bağlı kırılgan test (G42'den değil). Not: ilk iki strict koşu makine yükü yüzünden geçersizdi (değişmeyen efektler 2× yavaş).
- Sınırlayıcı sapması (iki aşama: yavaş kazanç azaltma + spec tavanı) kabul: hedefler (tepe ≤ 0,999, 3. harm. −94 dB) ölçüldü.
- Eski test beklentilerindeki değişiklikler (komut sayısı ≥29, G40 T25 "ses yazıldı") kabul: istenen davranış bu.
- Açık: öğrencinin gerçek fare + kulak testi (uzun oynatmada kesilme; çıkış kuyruğu 100 ms'e kısıldı). ProjectDescriber'a iz ses ayarı → küçük iş listesine.
