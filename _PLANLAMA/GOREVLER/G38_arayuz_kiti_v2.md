# G38 · Arayüz kiti v2: IconButton, ScrubSlider, "Göster" süpürmesi, sürüklenebilir zarf

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga A (G37 ‖ G38 ‖ G39), K-032 (3), K-033 |
| Bağımlılık | commit 6b93827 |
| Boyut | büyük |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Ortak kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu dosyanın en altındaki "WORKER RAPORU"nu yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi baştan sona oku (kod kuralları, katmanlar, tuzaklar, test düzeni). Bu promptla çelişirse bu prompt geçerlidir.
- AYNI ANDA 2 worker daha aynı klasörde çalışıyor (Dalga A: G37 ProjectDocument v2, G38 arayüz kiti, G39 ffmpeg hata denetimi + bilerek-boz).
  Dosya sahipliği aşağıdaki tabloda. Başkasının dosyasına DOKUNMA. "Ortak" dosyalarda yalnız EKLE (başkasının satırını değiştirme/silme) ve her
  düzenlemeden HEMEN ÖNCE dosyayı yeniden oku.
- Derleme başka worker'ın yarım değişikliği yüzünden kırılırsa (hata senin dosyanda değilse): 2–3 dk bekle, yeniden dene; onu düzeltmeye kalkma, raporda yaz.
  Kendi projeni ayrı derleyebilirsin: `dotnet build <proje.csproj>`.
- check.ps1'i yalnız işin sonunda çalıştır. Paralel koşular ortak %TEMP% klasörleri ve aynı anda ffmpeg yüzünden sahte KALDI verebilir: KALDI görürsen
  ilgili sandbox'ı tek başına yeniden çalıştır (`dotnet run --project tools\<Ad>Sandbox --no-build`) ve raporda belirt. Hız uyarıları (strict değil) kapı değildir.
- MyProject.UI.exe açıksa KAPATMA (öğrencinin olabilir); derleme kilitlenirse `-p:OutDir=<scratch>` ile derle ve raporda yaz.
- git commit ATMA. git stash / checkout / reset / clean / restore YAPMA (başkalarının yarım işi silinir). Ağaçta commit dışı `MyProject.Effects\Glsl\` ve
  `tools\ShaderUiSandbox\GlslSamples.cs` var (rafta bir görev): dokunma, silme.
- **Bilerek-boz kuralı (yeni, hepsine):** yazdığın her yeni kontrol grubunda en az bir "bilerek-boz" kontrolü olsun: bilinen KÖTÜ girdi kontrolden
  DÜŞMELİ (ör. bozuk dosya → hata bekleniyor), bilinen İYİ girdi GEÇMELİ. Böylece kontrolün gerçekten bir şey yakaladığı kanıtlanır.
  Çıktıda adı "bilerek-boz:" ile başlasın.

## Dosya sahipliği (Dalga A)
| Görev | Yalnız o yazar |
|---|---|
| G37 ProjectDocument v2 | MyProject.Engine\ kökündeki dosyalar (ProjectDocument*.cs, ProjectMigrations.cs, ProjectFile.cs, ProjectDescriber.cs, EditorSession.cs, Suggest.cs, TimeMap.cs, yeni Animatable/Timeline dosyaları — yeni dosyalar için `MyProject.Engine\Model\` klasörü kullanılabilir), MyProject.Engine\Commands\, tools\EngineSandbox, docs\PROJE_BICIMI.md (yeni) |
| G38 Arayüz kiti | MyProject.UI\Controls\ (yeni dosyalar + mevcut kit dosyaları), MyProject.UI\Editor\ItemInspector.cs, MyProject.UI\Editor\TransportBar.cs, MyProject.UI\Editor\EditorForm.cs (yalnız bağlantı), MyProject.UI\Editor\FullscreenPreviewForm.cs, MyProject.UI\Presets\ParamPanel.cs, tools\EditorUiSandbox, tools\PresetUiSandbox, docs\TASARIM.md (yalnız yeni kontrollerin bölümü) |
| G39 ffmpeg hata denetimi + bilerek-boz | MyProject.Video\ (AudioOutput.cs hariç), MyProject.Engine\Render\, MyProject.Engine\Preview\PreviewAudio.cs, tools\vfxcli\, tools\VideoSandbox, tools\RenderSandbox, tools\EffectsSandbox, tools\LibrarySandbox, tools\TimelineSandbox, tools\ExportUiSandbox |
| **Ortak (yalnız ekle, hemen önce yeniden oku)** | MyProject.Engine\EngineError.cs (yeni hata kodu sabitleri), MyProject.UI\UiTheme.cs (yeni belirteç), tools\McpSandbox\Program.cs (yalnız komut sayısı gibi sabitlerin güncellenmesi gerekirse) |
- Burada adı geçmeyen dosyaya (README.md, CLAUDE.md, check.ps1, Database\, BLL/DAL, MyProject.Effects\, hocanın/öğrencinin giriş formları, PreviewPlayer.cs …) DOKUNMA;
  gerekirse raporda "BM'den istek" olarak yaz.
- Ek (yalnız G38): MyProject.UI\Editor\ altında YENİ dosya açabilirsin (ör. ParamSweep.cs); Editor\Timeline\, Editor\Library\, Editor\Project\ senin değil.
- G37 aynı anda ProjectDocument'ı şema 2'ye çıkarıyor; mevcut özellikler (EffectItem.Intensity/Mix/Params/Envelope, doc.Media, EffectsTrack) uyumluluk için
  AYNI kalacak. Sen yalnız bunları kullan; yeni model alanlarına (klip, keyframe) bu görevde arayüz YAPMA.

## Görev
Öğrencinin geri bildirimi (gerçek kullanım): "Oynat/ses/tam ekran yazı değil simge olsun, üstüne gelince ne olduğu yazsın; sayı kutuları + oklar rahatsız,
parlaklık kaydırıcısı gibi rahat kaydırıcılar olsun; her parametrede bir 'Göster' düğmesi değeri en küçükten en büyüğe kendisi gezdirsin ki ne işe yaradığını
göreyim." Ayrıca zarf grafiğindeki noktalar sürüklenebilsin. Hepsi kitte (MyProject.UI\Controls\) yeniden kullanılabilir kontrol olur; ekranlar onları yerleştirir.

## Okunacak dosyalar
- MyProject.UI\UiTheme.cs, MyProject.UI\Controls\ (RoundButton — G35'teki çift Click hatasının düzeltmesine ve yorumuna bak; ModernSlider; NumberBox; EnvelopeGraph; ToggleSwitch)
- MyProject.UI\Editor\ItemInspector.cs, TransportBar.cs, FullscreenPreviewForm.cs, EditorForm.cs (yalnız inspector/transport bağlantıları), MyProject.UI\Presets\ParamPanel.cs
- MyProject.Engine\Preview\PreviewPlayer.cs (yalnız OKU: SetDocument, Seek, CurrentFrame) ; docs\TASARIM.md
- tools\EditorUiSandbox\ (G35Tests.cs: gerçek fare mesaj zinciri testi ve ayrı masaüstü yöntemi), tools\PresetUiSandbox

## Ayrıntılar

### 1) IconButton (kit)
- Simge yazı tipi: Windows 11 "Segoe Fluent Icons" (C:\Windows\Fonts\SegoeIcons.ttf), yoksa "Segoe MDL2 Assets" (segmdl2.ttf) — ikisi de makinede VAR. Dosya/telif yok.
  Yazı tipini UiTheme'e belirteç olarak ekle (ör. `UiTheme.IconFont(float size)`; ortak dosya: yalnız ekle) — formda `new Font` yazılmaz.
- Glifler (sabitleri tek yerde, adlı): Oynat E768, Durdur E769, Ses E767, Sessiz E74F, Tam ekran E740, Pencereye dön E73F, Önceki kare E892, Sonraki kare E893,
  Geri al E7A7, Yinele E7A6, Göster/oynat küçük E768, Rastgele (zar) E8B1, Varsayılana dön E72C. Var olmayan glif kare kutu gösterirse raporda yaz.
- Boyut 32x32 (küçük 24x24), yuvarlak 8 px; Ghost görünüm (zemin yok, üstüne gelince SurfaceRaised); etkin/basılı (Accent) durumu `Checked` ile (ör. Sessiz).
  İpucu (ToolTip) ZORUNLU, kısayol ile: "Oynat (Boşluk)", "Tam ekran (F)", "Önceki kare (←)".
- **Tek Click yolu:** Control'den türet ya da RoundButton'daki düzeltmeyi uygula; gerçek fare mesaj zincirinde 1 tık = 1 Click testi ZORUNLU (G35 yöntemi).
- TransportBar ve FullscreenPreviewForm'daki metin düğmeleri (Oynat/Durdur, kare ◀/▶, Ses açık/Sessiz, Tam ekran, Çık) → IconButton. Durum değişince glif + ipucu değişir.
  EditorForm'daki Geri Al/Yinele düğmeleri de IconButton olabilir (ipucu: "Geri al (Ctrl+Z)").

### 2) ScrubSlider (kit) — NumberBox + ok düğmeleri yerine
Blender/Figma/CapCut tarzı "kaydırma alanı": satırın TAMAMI kontroldür.
- Görünüm: yükseklik 32 px, yuvarlak 8 px, Surface zemin; değer oranında dolgu (Accent, %25 opaklık); solda etiket (Text), sağda değer + birim (MutedText birim).
- Sürükleme: fare basılıyken ≥ 3 px yatay hareket = sürükleme; değer değişimi = Δpx × (max−min) / genişlik. **Shift = 1/10 hassasiyet**, Ctrl = adıma yapıştır.
  Sürüklerken imleç gizlenir ve kontrol kenarına gelince sarmaz (basit tut: imleci gizle, Cursor.Position'ı başlangıca geri al — "sonsuz sürükleme"). Bırakınca imleç görünür.
- Sürüklemeden tıklama ya da çift tık = yazma kipi (içte metin kutusu); Enter kaydeder, Esc vazgeçer; hem "," hem "." ondalık kabul; aralık dışı → sınıra kırp.
- Sağ tık menüsü: "Varsayılana dön" (DefaultValue), "Değeri kopyala". Ctrl+tekerlek = adım (çıplak tekerlek PANEL kaydırmasıdır, değeri DEĞİŞTİRMEZ).
  Klavye: odaktayken ←/→ adım, Shift ile ×10.
- API: Minimum, Maximum, Value, DefaultValue, Step, Decimals, Unit, Label, IsInteger; olaylar ValueChanged (canlı) ve ValueCommitted (fare bırakma / Enter) —
  ModernSlider ile aynı anlam (geri al birleştirmesi buna dayanıyor). IThemeAware. Devre dışı durumu. Erişilebilirlik adı = etiket.
- Yerleşim: ItemInspector'da Başlangıç (ms), Şiddet, Karışım → ScrubSlider; arayüz adları: "Güç" (intensity), "Görünürlük %" (mix, 0–100 gösterilir, belgeye 0–1 yazılır),
  "Başlangıç". Tohum "Gelişmiş" katlanır bölümüne (varsayılan kapalı) + yanında zar IconButton (yeni tohum = mevcut tohum üretim yolunu kullan; render yolunda
  System.Random YASAK — UI'da yeni tohum üretmek serbest ama mevcut yardımcı varsa onu kullan).
  ParamPanel'de her sayı parametresi tek ScrubSlider satırı olur (bugünkü "etiket + NumberBox + altında kaydırıcı" bloğu yerine); renk parametreleri ColorSwatch kalır.
  ParamPanel preset ekranında da kullanılıyor: orada da çalışmalı (PresetUiSandbox). Testlerin kullandığı erişimciler (GetNumeric, AttackBox, StartBox…) değişirse testleri güncelle.

### 3) "Göster" süpürmesi (her sayı parametresinin satırında küçük ▷ IconButton)
- Basınca: değer 2000 ms'lik döngüde en küçükten en büyüğe ve geri gider: v(t) = min + (max−min)·(1 − cos(2π·t/2000))/2 (kosinüs = uçlarda yavaşlar,
  ortada hızlı; göz uç değerleri daha uzun görür). Tekrar basınca, başka satırın Göster'i basılınca, öğe seçimi değişince ya da Esc → durur ve ESKİ değere döner.
- **Belgeye yazılmaz:** süpürme EditorSession komutu GÖNDERMEZ (geri al geçmişi ve "kaydedilmedi" durumu değişmez). Yalnız önizleme: oturumun belge
  kopyasında o parametre değiştirilip `PreviewPlayer.SetDocument(kopya)` ile verilir (~30 Hz); durunca oturumun gerçek belgesi yeniden verilir.
  Bu düzeni küçük bir sınıfta topla (ör. MyProject.UI\Editor\ParamSweep.cs); form yalnız bağlar.
- Oynatma kafası öğenin zaman aralığında değilse ya da zarf o anda ~0 ise: süpürme başında kafayı öğenin zarf tepesine (startMs + attackMs) götür ki etki görünsün;
  durunca eski konuma dön. Oynatma duruyorsa da her SetDocument'ta kare yeniden çizilmeli (PreviewPlayer'ın davranışını OKU; çizmiyorsa raporda BM'den istek yaz).
- Satırda süpürme sürerken değer metni canlı değişir, ▷ simgesi ■ (E71A) olur.

### 4) Sürüklenebilir zarf (EnvelopeGraph)
- Üç tutamak: yükseliş tepesi (x = attackMs), tutma sonu (x = attack+hold), sönüm sonu (x = attack+hold+decay). Yatay sürükleme; Shift ince; sınırlar ≥ 0;
  tutamak üstündeyken imleç ↔ ve ipucu "Yükseliş 40 ms". Değişiklik ValueChanged (canlı) / ValueCommitted (bırakma) → inspector mevcut zarf komutunu gönderir
  (bugün sayı kutularının gönderdiği komutun aynısı; tek bırakma = tek geri al adımı).
- Eğri seçimi (exp/linear/smooth/bounce): SegmentedTabs ya da küçük düğmeler; her seçenekte o eğrinin minik çizimi (kod ile çizilmiş, 24x16).
- Zarf sayı kutuları (AttackBox/HoldBox/DecayBox) ScrubSlider olur (grafiğin altında, "Gelişmiş" değil).

## Hedef değerler
- Satır yüksekliği 32 px (100 % DPI), satırlar arası UiTheme boşluğu; denetçi 320 px genişlikte etiket + değer kesilmeden sığar (uzun etiket "…" ile kısalır, ipucunda tamamı).
- Sürükleme: 100 px sürükleme, 0–100 aralığında 200 px genişlikte = +50; Shift ile = +5 (±0,5).
- Süpürme: 2000 ms döngü; 1000 ms'de değer max (±%2); durunca değer eskisiyle bayt bayt aynı, geri al sayısı değişmemiş.

## Testler
- EditorUiSandbox: IconButton ve ScrubSlider gerçek fare mesaj zinciriyle (G35'teki ayrı masaüstü yöntemi; ekran kilitliyse o yöntem yine çalışır):
  1 tık = 1 Click; sürükleme deltası; Shift; çift tık → yazma kipi, "12,5" Enter → 12.5; Esc vazgeçer; sağ tık varsayılan; çıplak tekerlek değeri değiştirmez.
- Göster: sahte ses çıkışıyla oynatıcıya giden SetDocument sayısı ≥ 40 (2 sn), değerler min'e ve max'a %2 içinde yaklaşıyor; durunca oturum belgesi değişmemiş,
  geri al sayısı aynı, IsDirty aynı.
- Zarf: tutamak sürükle → tek ValueCommitted → tek geri al adımı.
- **bilerek-boz:** StandardClick açık bir test düğmesi gerçek fare zincirinde 2 Click vermeli ve testin "1 tık = 1 Click" kontrolü onu YAKALAMALI;
  süpürmede bilerek komut gönderen sahte bir uygulama "geri al sayısı değişmedi" kontrolünden DÜŞMELİ.
- PresetUiSandbox: ParamPanel değişikliğiyle preset ekranı çalışıyor.
- İki temada screen_*.png (tools\Shared\ScreenCapture, PrintWindow): denetçi, TransportBar, preset ekranı. Kendin bak: kesik etiket, üst üste binme, sistem rengi kalıntısı yok.

## Bitti sayılır
- [ ] IconButton + TransportBar/tam ekran simgeleri, ipuçları; gerçek fare testi 1 tık = 1 Click
- [ ] ScrubSlider denetçide ve ParamPanel'de; sürükle/Shift/yazma/sağ tık/klavye çalışıyor
- [ ] Göster süpürmesi belgeye dokunmadan önizlemede çalışıyor
- [ ] Zarf tutamakları sürüklenebiliyor, tek bırakma = tek geri al
- [ ] docs\TASARIM.md'de yeni kontrollerin kısa bölümü
- [ ] bilerek-boz kontrolleri; check.ps1 çıkış 0 (paralel koşu sahte KALDI verebilir: tek başına yeniden koş)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, screen png yolları, sorunlar,
tahminler, BM'den istekler; öğrenciye 3–6 cümle "Ne öğrendik?" (kosinüs süpürmesi neden uçlarda yavaşlar; "sonsuz sürükleme" nasıl çalışır).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- GERÇEK FAREYLE dene: Oynat simgesi, ScrubSlider sürükleme (imleç gizle/geri al hissi), Göster, zarf tutamağı. PerformClick'e güvenme.
- Göster duraklatılmış önizlemede kare yeniden çiziyor mu? PreviewPlayer'a dokunmadan nasıl çözüldü?
- ParamPanel'in preset ekranındaki görünümü (iki tema).
- G37 ile EditorForm çakışması var mı (G37 yalnız Engine'e yazıyor; uyumluluk özellikleri).

---

## WORKER RAPORU
**Durum: ✅ G38 bitti** (commit atılmadı). Devam oturumu: önceki worker'ın ağaçtaki işi doğrulandı, eksik testler yazıldı.

**Değişen/yeni dosyalar (G38):** `MyProject.UI\Controls\IconButton.cs` (yeni), `ScrubSlider.cs` (yeni), `EnvelopeGraph.cs`, `SegmentedTabs.cs`; `MyProject.UI\Editor\ParamSweep.cs` (yeni), `ItemInspector.cs`, `TransportBar.cs`, `FullscreenPreviewForm.cs`, `EditorForm.cs`; `MyProject.UI\Presets\ParamPanel.cs`; `UiTheme.cs` (yalnız belirteç ekleme); `tools\EditorUiSandbox\G38Tests.cs` (yeni, bu oturum), `Program.cs` (RunG38Tests çağrısı + ScrubSlider uyarlaması), `G35Tests.cs`; `tools\PresetUiSandbox\Program.cs`; `docs\TASARIM.md` ("Arayüz kiti v2 (G38)" bölümü). Not: `tools\ExportUiSandbox\Program.cs` ağaçta değişik ama G39'un.

**Bitti sayılır:** ✅ IconButton + TransportBar/tam ekran simgeleri/ipuçları, gerçek fare zinciri 1 tık = 1 Click · ✅ ScrubSlider denetçide ve ParamPanel'de (sürükle +50, Shift +5, "12,5"/"33.25" Enter, 500→100 kırpma, Esc, sağ tık varsayılan, çıplak tekerlek değişmez, Ctrl+tekerlek, ←/→) · ✅ Göster: 2 sn'de 63 belge kopyası, değer min..max (0…1), belge JSON/sürüm/geri al/kirli aynı, Esc + seçim değişimi + yeniden basma durdurur, kafa 0→1100→0 · ✅ Zarf tutamağı sürükle → 8 canlı olay, TAM 1 ValueCommitted, tek geri al · ✅ TASARIM.md · ✅ bilerek-boz kontrolleri (StandardClick'li düğme 2 Click verip yakalanıyor; süpürmede komut gönderen sahte uygulama "iz yok" kontrolünden düşüyor; Esc↔Enter ayrımı; uzun etiket kısalır/kısa kısalmaz; tutamak olmayan yerden sürükleme zarfı değiştirmez; geri al sonrası zarf eski).
Not: tüm glifler simge yazı tipinde var (kare kutu çıkan glif yok).

**check.ps1:** çıkış ≠ 0, 3 KALDI, hiçbiri G38 kodundan değil:
- EditorUiSandbox: yalnız `SendInput gerçek fare tıkı → RoundButton.Click TAM 1 kez (bulunan 0)` (G35'in gerçek-imleç testi; paralel koşuda pencere/imleç yarışı). Tek başına 2 kez yeniden koşturuldu: ikisi de TÜM KONTROLLER GEÇTİ (çıkış 0).
- RenderSandbox (`commands → geçerli JSON dizi, 9 komut -> 28`, G37 komut sayısı değişimi/G39 alanı) ve VideoSandbox (`Yetim ffmpeg süreci yok [önce 1, sonra 2]`, paralel ffmpeg) → G39/G37'nin; ben dokunmadım.
- PresetUiSandbox geçti.

**Ekran görüntüleri:** `%TEMP%\EditorUiSandbox\screen_g38_dark.png`, `screen_g38_light.png` (tam yol: C:\Users\Gly\AppData\Local\Temp\EditorUiSandbox\). Baktım: kesik etiket, üst üste binme, sistem rengi kalıntısı yok. Açık temada Güç satırında "0,850" dolgu kenarına yakın ama okunuyor.

**BM'den istek / notlar:** TransportBar ve preset ekranı için ayrı PNG alınmadı (denetçi + TransportBar aynı editör görüntüsünde iki temada görünüyor). Tohum üretimi UI'da `ItemInspector.NewSeed` (System.Random, yalnız UI; render yolunda değil).

**Ne öğrendik?** Kosinüs süpürmesi: (1−cos)/2 uçlarda eğimi sıfıra yakın olduğu için değer min/max yakınında yavaşlar, ortada hızlanır; göz en ayırt edilir uç hâlleri daha uzun görür (üçgen dalgada uçta ani dönüş olurdu). "Sonsuz sürükleme": değer, imlecin konumundan değil iki fare mesajı arasındaki Δpx'ten hesaplanır; her harekette imleç basılan noktaya geri konup oradan sayılır, böylece fare ekran kenarına hiç varmaz. Shift ölçeği 1/10'a böler. Test dersi: PerformClick çift Click hatasını gizler; gerçek mesaj zinciri ve bilerek bozuk düğme kontrolün işe yaradığını kanıtlar.

### DEVAM NOTU (BM, 2026-10-30): ilk worker (Opus) oturum sınırında durdu, iş ağaçta yarım
Git'e bakıp ağaçtaki yarım işin üstüne devam et; hiçbir şeyi geri alma (git stash/checkout/reset YOK).
- **Ağaçta var (çalıştığı doğrulanmadı):** `Controls\IconButton.cs`, `Controls\ScrubSlider.cs`, `Editor\ParamSweep.cs`, EnvelopeGraph, SegmentedTabs, ItemInspector, TransportBar, FullscreenPreviewForm, EditorForm, ParamPanel, UiTheme değişiklikleri. Çözümde G38 kaynaklı derleme hatası görülmedi (tek hata G37'nin EngineSandbox'ı). PresetUiSandbox testleri uyarlandı.
- **Yarım:** `tools\EditorUiSandbox`'a G38 testleri (gerçek fare zinciri, Göster, zarf, bilerek-boz) yazılıyordu; son düzenlemeler bu dosyadaydı. Promptun "Testler" listesiyle karşılaştır, eksikleri tamamla.
- **Yapılmadı:** iki temada screen_*.png'lere bakma, `docs\TASARIM.md` bölümü, check.ps1, bu rapor.
- G37'nin EngineSandbox'ı bitmeden check.ps1 derlemede kalabilir (`T21…T28`): o zaman sandbox'ları tek tek çalıştır ve raporda yaz.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay (BM, 2026-11-03; commit bekliyor, ÖĞRENCİ GERÇEK FAREYLE DENEYECEK). Strict check tek başına 13 sandbox GEÇTİ (worker'ın 3 KALDI'sı paralel koşudandı). screen_g38_dark/light.png bakıldı: kesik/binme yok, zarf tutamakları ve ▷ görünür. ParamSweep komut göndermiyor (yalnız önizleme kopyası). Cila (EKSIKLER §D): denetçide iki "Güç" satırı (ortak intensity + flaş parametresi) karışıyor; ekranda iki birincil düğme (Dışa Aktar + Preset olarak kaydet).
