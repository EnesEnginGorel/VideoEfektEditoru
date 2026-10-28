# G35 · Oynat tepkisizliği (kök neden) + önizlemede ses + tam ekran önizleme

| Alan | Değer |
|---|---|
| Dalga | M1 gösterim hazırlığı (G35 ‖ G36) |
| Bağımlılık | commit 5ef439c |
| Boyut | büyük |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu dosyanın en altındaki "WORKER RAPORU"nu yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi baştan sona oku (kod kuralları, tuzaklar, test). Bu promptla çelişirse bu prompt geçerlidir.
- AYNI ANDA G36 çalışıyor: MyProject.UI\ kökündeki hocanın formları (LoginForm, UserMainForm, AdminMainForm, MainMenuExtras), MyProject.UI\Settings\,
  MyProject.UI\UiTheme.cs (yalnız ekleme), tools\ThemeUiSandbox. Bunlara DOKUNMA (UiTheme.cs'e ekleme gerekirse: yalnız ekle, hemen önce yeniden oku).
- Senin dosyaların: MyProject.Engine\Preview\, MyProject.Video\ altında YENİ ses dosyaları (AudioReader.cs, AudioOutput.cs gibi), MyProject.UI\Editor\
  (EditorForm, TransportBar, PreviewView, yeni FullscreenPreviewForm; Timeline\ ve Library\ hariç), tools\EditorUiSandbox, tools\RenderSandbox (oynatıcı testleri).
- MyProject.UI.exe öğrencinin bilgisayarında AÇIK olabilir (Visual Studio da açık): derleme kilitlenirse KAPATMA; `dotnet build -p:BuildProjectReferences=false`
  ile kendi deneme programını derleyebilirsin ya da raporda yaz. check.ps1'i işin sonunda çalıştır. git commit/stash/checkout/reset YAPMA.

## Görev
### 1) A1: "Oynat düğmesine basınca hiçbir şey olmuyor" (öğrenci, gerçek uygulamada, her videoda) — ÖNCE KÖK NEDENİ ÖLÇ, sonra düzelt
BM'nin ölçtükleri (tekrar etme, üstüne kur): scratch bir konsol programı `new EditorForm(new BuiltInEffectSource())` + `OpenVideoAsync` + TransportBar'ın `_play`
düğmesine `PerformClick` → 1080p yatay, döndürülmüş dikey (display_rotation 90) ve öğrencinin 478x850 VFR WhatsApp klibinde kafa gerçek zamanla ilerliyor
(3 sn → ~3100 ms), düğme metni "Durdur" oluyor. Yönetilen z-sırasında düğmenin ortasında düğmenin kendisi var. Yani PerformClick yolu SAĞLAM; fark gerçek uygulamada.
Ölçülmemiş farklar (hepsini dene, hangisi olduğunu raporla):
  (a) GERÇEK fare tıklaması: SendInput ile düğmenin ekran ortasına sol tık (ekran kilitliyse WindowFromPoint kilit ekranını döndürür → testi atla, BİLGİ yaz);
      RoundButton OnMouseDown/OnMouseUp/OnClick zinciri; tıklamadan önce odak başka kontroldeyse (zaman çizgisi, kütüphane arama kutusu) ilk tık yalnız odak mı alıyor?
  (b) Boşluk tuşu: odak zaman çizgisinde/arama kutusunda/parametre panelindeyken Space Oynat'a gidiyor mu (ProcessCmdKey yolu)?
  (c) Uygulamanın asıl açılış yolu: Program.Main → LoginForm → UserMainForm → (MainMenuExtras) Video Editörü — EditorForm bu yolla açılınca da (ör. `new EditorForm()`
      parametresiz kurucu, EditorEffectSource.Create + BllEditorLibrary) oynatıcı Attach ediliyor mu; kurtarma önerisi / proje menüsü (G26) durumu, video
      sürükle-bırak ile açma (OpenVideoAsync dışındaki yol), "Son projeler"den açma (SyncPlayerMedia) sonrası Oynat.
  (d) Oynatıcı iş parçacığı meşgul/kilitli: Play() kuyruğa giriyor ama işlenmiyor mu (ör. küçük resim/şerit üretimi, GetRaw'da StartReader beklemesi)? Kuyruk
      uzunluğu ve son işlenen komut zamanı için iç sayaç ekle ve teste koy.
  Bulduğun kök nedeni düzelt; düzeltmeyi kanıtlayan test yaz (EditorUiSandbox: gerçek açılış yoluna en yakın kurulum + mümkünse SendInput, değilse aynı olay zinciri).
  Hiçbirinde tekrar edemezsen: hepsini raporla, uygulamaya oynatıcı tanı günlüğü ekle (%LOCALAPPDATA%\VideoEfektEditoru\logs\preview.log: Play/Pause/Seek istekleri,
  işlenme zamanı, hata) — öğrenci bir kez deneyip günlüğü BM'ye verecek.

### 2) Önizlemede ses (bugün HİÇ yok — PreviewPlayer yalnız görüntü)
- MyProject.Video (efekt/Skia bilmez): AudioReader — çalışma kopyasından `ffmpeg -ss <sn> -i <yol> -vn -ac 2 -ar 48000 -f s16le pipe:1` (FfmpegProcess kalıbı, Job Object,
  asenkron stderr, iptal); AudioOutput — winmm waveOut P/Invoke (NuGet YOK), 48 kHz s16 stereo, 4–6 tampon x ~50 ms, Play/Pause/Stop, ses seviyesi 0–1 (örnekleri
  çarparak), "şu ana kadar çalınan örnek" sayacı (waveOutGetPosition). Ses aygıtı yoksa sessiz devam (hata değil, bir kez durum mesajı).
- PreviewPlayer: Play → o anki kareden ses başlar; Pause/Seek/sona varma → ses durur; Seek sonrası oynuyorsa yeni konumdan yeniden başlar.
  Eşzamanlama: oynarken saat SES saatidir (çalınan örnek / 48000) — video kareyi ona göre seçer; ses yoksa bugünkü Stopwatch saati. Kayma ≤ 40 ms hedef.
  Efektler sesi etkilemez. Sessiz videoda (ses akışı yok) ses yolu hiç açılmaz.
- TransportBar: ses düğmesi (sessiz/açık, kit RoundButton Ghost) + küçük ModernSlider ses seviyesi (0–100, varsayılan 80); tercih yalnız bu oturum (kalıcı değil).
  Bu önizleme sesidir; dışa aktarma sesi DEĞİŞMEZ.
### 3) Tam ekran önizleme
- F tuşu, önizlemeye çift tık ya da TransportBar'da "Tam ekran" (Ghost) → FullscreenPreviewForm: kenarlıksız, ekranı kaplar (formun bulunduğu ekran), siyah zemin,
  görüntü en-boy oranı korunarak sığar (dikey video ortada, yanlar siyah). Fare 2 sn durunca imleç + alt şerit (Oynat/Durdur, kafa, süre) gizlenir, hareket edince
  görünür. Esc / F / çift tık → çıkar. Space oynat/durdur, ←/→ kare. Aynı PreviewPlayer'ın FrameReady'sini çizer (ikinci oynatıcı YOK); çıkınca editör aynı
  konumdan devam eder.

## Testler
- EditorUiSandbox: A1 kanıt testi; ses: AudioOutput'u sahte çıkışla (arayüz) değiştirerek Play → çalınan örnek artıyor, Pause → duruyor, Seek → yeniden başlıyor,
  ses saati ile kafa farkı ≤ 40 ms (sahte çıkış gerçek zamanlı tüketsin); sessiz videoda ses yolu açılmıyor; tam ekran formu açılıyor/Esc ile kapanıyor, oynarken açılınca
  oynamaya devam; dikey videoda görüntü dikdörtgeni ekran ortasında ve oranı doğru (±1 px); iki temada screen_*.png (tools\Shared\ScreenCapture; ekran kilitliyse BİLGİ).
- RenderSandbox (oynatıcı testleri): eski kontroller geçer.
- Gerçek ses aygıtıyla küçük bir el denemesi yapamıyorsan raporda söyle; BM öğrenciyle dener.

## Bitti sayılır
- [ ] A1 kök nedeni raporda kanıtla (ya da tanı günlüğü + denenen 4 yolun sonucu)
- [ ] Oynatırken ses geliyor (sahte çıkış testi + mümkünse gerçek aygıt), sessiz/seviye çalışıyor, eşzamanlama ≤ 40 ms
- [ ] Tam ekran F/çift tık/Esc; dikey video doğru oranda
- [ ] check.ps1 çıkış 0 (G36'nın paralel koşusu sahte KALDI verebilir: tek başına yeniden koş)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, A1'in kök nedeni ve kanıtı, sorunlar,
tahminler, BM'den istekler; öğrenciye 3–6 cümle "Ne öğrendik?" (ses saati neden video saatinden iyi; waveOut tamponları).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- A1 gerçekten kanıtlandı mı, yoksa "tekrar edemedim" mi? İkincisiyse tanı günlüğü var mı?
- Ses iş parçacığı ve Job Object; uygulama kapanınca ffmpeg ölüyor mu.
- Öğrenciyle elle dene: ses, tam ekran, Oynat fareyle.

---

## WORKER RAPORU

### Özet
- **A1 kök nedeni bulundu ve düzeltildi:** `RoundButton` (kit) GERÇEK fare tıkında `Click`'i **iki kez** tetikliyordu → Oynat: `Play()` + hemen ardından `Pause()`.
  PerformClick/klavye tek yoldan geçtiği için BM'nin ölçümünde ve tüm eski testlerde görünmüyordu.
- Önizlemede ses (waveOut, ses saati) ve tam ekran önizleme eklendi. Bütün sandbox'lar geçti (aşağıda; check.ps1 derlemesi yalnız dosya kilidi yüzünden kaldı).

### A1 kök neden ve kanıt
- Mekanizma: `RoundButton : Button` kurucusunda `ControlStyles.UserPaint` **ve** `ControlStyles.StandardClick` açıktı. `Button.OnMouseUp`
  UserPaint iken `OnClick`'i kendisi çağırır; StandardClick açıkken `Control.WmMouseUp` da bir kez daha çağırır → 1 tık = 2 Click.
  `TransportBar.TogglePlay` ilk Click'te `Play()` kuyruğa atar; render iş parçacığı bunu mikro saniyelerde işler (`IsPlaying = true`); ikinci Click
  `IsPlaying` true gördüğü için `Pause()` atar → düğme "Oynat" kalır, kafa kıpırdamaz. Her videoda, her tıkta.
- Ölçüm (ekran kilitliydi → `WindowFromPoint` kilit ekranını veriyor; bu yüzden testi `CreateDesktop` ile AYRI bir Windows masaüstünde çocuk süreçte
  çalıştırdım: orada WindowFromPoint bizim penceremizi verir ve WM_LBUTTONDOWN/UP → WmMouseUp → OnMouseUp → OnClick zincirinin tamamı gerçek fare gibi çalışır):
  - Düz `Button`: 1 Click; `RoundButton`: **2 Click**.
  - Eski derlemeyle gerçek EditorForm + 1280x720 video, Oynat'a mesajla tık: **20/20 denemede oynamadı** (her seferinde "clicks 2", kare 0→0).
    Aynı düzenekte `PerformClick`: 5/5 oynadı (clicks 1). Düzeltmeden sonra mesajla tık: **0/20 başarısız** (clicks 1, kare 0→~20, metin "Durdur").
- Yan etkiler (aynı hata): "kare ▶/◀" tek tıkta 2 kare atlıyordu; **Geri Al/Yinele tek tıkta 2 adım** gidiyordu (tüm RoundButton'lar);
  `ToggleSwitch : CheckBox` aynı desen → tık iki kez değişip **hiç değişmiyordu**. İkisi de düzeltildi.
- Düzeltme: `RoundButton` ve `ToggleSwitch` kurucusunda `StandardClick` kapalı (yorumla açıklandı). Diğer kit kontrolleri `Control`'den türer, tek yol: sorun yok.
- Denenen 4 yol:
  - (a) gerçek tık: KÖK NEDEN (yukarıda). Odak zaman çizgisinde/arama kutusundayken ilk tık da oynatıyor (test var). SendInput gerçek fare testi
    sandbox'ta var ama ekran kilitli olduğu için bu koşuda BİLGİ ile atlandı.
  - (b) Boşluk: zaman çizgisi/parametre panelinde Oynat'a gidiyor. AYRI hata bulundu: **odak kütüphane arama kutusundayken Boşluk (ve J/K/L)
    yazılmıyor, kısayol olarak yutuluyordu**. Düzeltildi: yazı kutusundayken `HandleKey` hiçbir tuşu almaz (Home/End'deki eski kural genelleşti).
  - (c) açılış yolları: `new EditorForm()` (EditorEffectSource.Create + BllEditorLibrary, DB ile), sürükle-bırakla video açma — ikisinde de oynatıcı
    bağlı, gerçek tık oynatıyor (test var). "Son projeler" de aynı `SyncPlayerMedia → Player.Open` yolundan geçer (kodla doğrulandı, ayrı test yok).
  - (d) oynatıcı iş parçacığı: kilit yok. Yeni sayaçlar `QueueLength`, `CommandsProcessed`, `MsSinceLastCommand`, `PlayRequests`, `PauseRequests`;
    tık sonrası kuyruk 0, Play 1 / Pause 0 (teste konuldu). Tanı günlüğü (preview.log) kök neden bulunduğu için EKLENMEDİ.

### Ses
- `MyProject.Video\AudioReader.cs`: `ffmpeg -ss <sn> -i <yol> -vn -ac 2 -ar 48000 -f s16le pipe:1` (FfmpegProcess: Job Object, asenkron stderr),
  `Cancel()` iptal, `HasAudioStream(path)` (ffprobe).
- `MyProject.Video\AudioOutput.cs`: `IAudioOutput` arayüzü + `WaveOutAudioOutput` (winmm P/Invoke, NuGet yok): 48 kHz s16 stereo, 5 × 50 ms tampon
  (yönetilmeyen bellek), CALLBACK_EVENT, Pause/Resume/Reset, ses seviyesi örnek çarpımıyla, `PlayedFrames` = `waveOutGetPosition(TIME_SAMPLES)`.
  Aygıt yoksa `Open` false + mesaj → oynatıcı bir kez `AudioNotice` (durum çubuğunda bilgi, hata değil), görüntü sessiz oynar.
- `MyProject.Engine\Preview\PreviewAudio.cs`: besleyici iş parçacığı (okuyucu → çıkış); yalnız render iş parçacığı yönetir.
- `PreviewPlayer`: Oynat → o anki kareden ses; Pause/StepFrames/sona varma/hata → ses durur; oynarken Seek → yeni konumdan yeniden başlar.
  Saat = ses saati (çalınan örnek / 48000); ses bitince/750 ms takılınca Stopwatch'a KESİNTİSİZ geçer. Sessiz videoda ses yolu hiç açılmaz
  (ilk Oynat'ta bir kez ffprobe). `PreviewPlayer.DefaultAudioOutput` (statik üretici; sandbox sahte çıkış verir, testte hoparlör çalmaz).
- TransportBar artık iki satır: üstte konum + süre, altta ◀ kare / Oynat / kare ▶ … "Ses açık/Sessiz" (Ghost) + ses seviyesi ModernSlider
  (0–100, varsayılan 80, yalnız oturum) + "Tam ekran" (Ghost). Dışa aktarma sesi değişmedi.
- Ölçüm: sahte çıkışta ses − kare farkı en kötü 33,3 ms (ortanca 19 ms); **gerçek waveOut aygıtında** (seviye 0 = duyulmaz) ses saati 716 ms'de
  709 ms ilerledi, en kötü fark 32,3 ms. Duyarak el denemesi YAPILMADI (ekran kilitliydi): BM öğrenciyle denesin.

### Tam ekran
- `MyProject.UI\Editor\FullscreenPreviewForm.cs`: kenarlıksız, formun ekranı, siyah (PreviewBackground), aynı PreviewPlayer'ın FrameReady'sini
  çizer (`PreviewView.Borderless`), alt şerit = TransportBar (üstte yüzer, "Çık (Esc)"), fare 2 sn durunca şerit + imleç gizlenir.
  F / önizlemeye çift tık / "Tam ekran" açar; Esc / F / çift tık / "Çık" kapatır; Boşluk, ←/→ çalışır. Çıkınca editör aynı konumdan sürer.
- Dikey video (1707x1067 ekranda): görüntü 600,19x1067, merkez (853,5; 533,5) = ekran ortası, 9:16.

### Değişen dosyalar
- Yeni: `MyProject.Video\AudioReader.cs`, `MyProject.Video\AudioOutput.cs`, `MyProject.Engine\Preview\PreviewAudio.cs`,
  `MyProject.UI\Editor\FullscreenPreviewForm.cs`, `tools\EditorUiSandbox\G35Tests.cs`
- Değişen: `MyProject.Engine\Preview\PreviewPlayer.cs`, `MyProject.UI\Editor\{EditorForm,PreviewView,TransportBar}.cs`,
  `tools\EditorUiSandbox\Program.cs` (partial, `Main(string[] args)`, sahte ses, G35 çağrısı, sessiz test videosu)
- **Görev listemin DIŞINDA (kök neden orada):** `MyProject.UI\Controls\RoundButton.cs`, `MyProject.UI\Controls\ToggleSwitch.cs` — yalnız
  kurucudaki SetStyle satırı + yorum. G36'nın dosyalarına dokunulmadı. Yeni proje yok (sln/slnx değişmedi).

### ✅/❌
- ✅ A1 kök nedeni kanıtlandı + düzeltildi + kanıt testi (EditorUiSandbox G35-1, ayrı masaüstünde gerçek mesaj zinciri)
- ✅ Oynatırken ses (sahte çıkış testi + gerçek aygıt ölçümü), sessiz/seviye, eşzamanlama ≤ 40 ms — ❌ kulakla dinleme yapılmadı
- ✅ Tam ekran F / çift tık / Esc / düğme; dikey video oranı ve ortası ±1 px
- ⚠️ check.ps1: **çıkış 1, yalnız derleme adımında MSB3027/MSB3021** — `MyProject.UI\bin\Debug\net48\*.dll` dosyaları öğrencinin açık
  `MyProject.UI.exe` (PID 30440) ve Visual Studio tarafından kilitli; `error CS` 0. Kapatmadım (talimat). Eşdeğeri koştum:
  `dotnet build MyProject.sln -p:OutDir=<scratch>` → 0 hata; her sandbox ayrı OutDir'e derlenip depo kökünden çalıştırıldı:
  EditorUi 286, Effects, Engine 129, ExportUi 45, Library 115, PackUi 25, PresetUi 39, **Render 90**, ShaderUi 51, ThemeUi 238, Timeline 79, Video
  → hepsi TÜM KONTROLLER GEÇTİ; McpSandbox alternatif klasörde vfxmcp.exe'yi bulamadı (göreli yol), normal yerinde `dotnet run --no-build` → 62 GEÇTİ.
  Uygulama kapanınca BM `check.ps1`'i bir kez daha koşmalı.

### git status --short (benim dosyalarım; diğerleri G36 ve _PLANLAMA)
```
 M MyProject.Engine/Preview/PreviewPlayer.cs
 M MyProject.UI/Controls/RoundButton.cs
 M MyProject.UI/Controls/ToggleSwitch.cs
 M MyProject.UI/Editor/EditorForm.cs
 M MyProject.UI/Editor/PreviewView.cs
 M MyProject.UI/Editor/TransportBar.cs
 M tools/EditorUiSandbox/Program.cs
?? MyProject.Engine/Preview/PreviewAudio.cs
?? MyProject.UI/Editor/FullscreenPreviewForm.cs
?? MyProject.Video/AudioOutput.cs
?? MyProject.Video/AudioReader.cs
?? tools/EditorUiSandbox/G35Tests.cs
```

### Sorunlar / tahminler / BM'den istekler
- Öğrencinin şu an açık olan exe'si eski derleme (27.10): düzeltmeyi görmesi için uygulamayı kapatıp yeniden derlemesi gerekiyor.
- Ekran kilitli olduğundan ScreenCapture CopyFromScreen alamadı; screen_g35_*.png PrintWindow yedeğiyle alındı (%TEMP%\EditorUiSandbox). Görsel
  olarak kontrol ettim: iki satırlı çubuk ve dikey tam ekran doğru. Tam ekran PNG'sinde şerit görünüyor (yakalama sırasında pencere etkinleşti; işlev testi geçiyor).
- Tam ekranda şerit görüntünün ÜSTÜNDE yüzer (gizlenip görününce görüntü zıplamasın diye); dikey/yatay videonun alt şeridi şeridin altında kalır.
- Oynarken her Seek ses ffmpeg'ini yeniden başlatır (~50 ms); oynarken sürüklemede ses kesik kesik gelebilir (Seek'ler birleştirildiği için sınırlı).
- İstek: BM öğrenciyle sesi kulakla denesin (özellikle Bluetooth kulaklık: gecikme büyükse ses saati yine doğru, görüntü bekler).
- İstek: kit değişikliği (StandardClick) tüm ekranların düğmelerini etkiler — Geri Al artık tek adım; G36 incelemesinde de göz atılsın.

### Ne öğrendik? (öğrenciye)
Bilgisayarda iki ayrı saat vardır: ses kartının saati ve işlemcinin saati (Stopwatch); ikisi zamanla birbirinden kayar. Kulak ses
kesintisini ve hızlanmayı hemen fark eder, gözse bir karenin biraz geç gelmesini neredeyse fark etmez; bu yüzden sesi asıl saat yapıp görüntüyü ona uydururuz:
"hoparlörden şu ana kadar kaç örnek çıktı ÷ 48000" = geçen süre, ekrandaki kare de bu süreye göre seçilir. waveOut'a tek büyük parça değil, birkaç
küçük tampon (5 × 50 ms) veririz: biri çalarken diğerleri sırada bekler ve ses kesintisiz akar; tampon çok azsa yetişemeyip çıtırdar, çok fazlaysa
Durdur'a basınca ses gecikmeli susar. Bir de: düğme testinde `PerformClick` gerçek fareyle aynı yoldan geçmez — bu hata ancak gerçek fare mesajlarıyla test edince ortaya çıktı.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay (commit 9d39630). BM strict check.ps1 (tek başına, 2026-10-28): çıkış 0, 13 sandbox. A1 kök nedeni ikna edici ve kanıt testli: RoundButton UserPaint + StandardClick → gerçek tıkta 2 Click (öğrencinin ekran kaydında düğme "Oynat"ta kalıyor; kayıt 10-27 derlemesiyle). BM dersi: PerformClick yanıltıcı (hafıza ui-click-testing). Ses: waveOut + ses saati; kulakla dinleme öğrenciyle.
