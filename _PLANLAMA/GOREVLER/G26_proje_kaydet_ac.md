# G26 · Proje kaydet/aç (.vfxproj) + otomatik kayıt + dış değişikliği canlı yükleme

| Alan | Değer |
|---|---|
| Dalga | M2-1 (G26…G34 paralel) |
| Bağımlılık | M1 ✅ (commit 200926e) |
| Boyut | büyük |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
Önce C:\Proje\_PLANLAMA\GOREVLER\_M2_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G26'sın.

## Görev
Editörde proje kaydet/aç yok: kullanıcı uygulamayı kapatınca işi kaybolur. Motor tarafı hazır: MyProject.Engine\ProjectFile.cs (atomik Save/Load),
ProjectDocument (JSON, schemaVersion), vfxcli zaten .vfxproj yazıp okuyor. Bu görevde editöre proje dosyası iş akışını ekle ve dosyayı "API" yap:
dosya diskte başka bir program (vfxcli, MCP sunucusu, öğrencinin LLM'i) tarafından değişince editör onu canlı yüklesin (K-016).

### 1) Engine (sahibisin)
- MediaRef'e isteğe bağlı `SourcePath` (orijinal video; Path = çalışma kopyası). JSON'da `media.sourcePath`; yoksa null. schemaVersion 1 kalır (alan isteğe bağlı,
  eski dosyalar aynen açılır); ProjectMigrations'a dokunman gerekmiyorsa dokunma. setMedia komutuna isteğe bağlı `sourcePath` argümanı (şemada açıklamasıyla).
- EditorSession.ReplaceDocument(ProjectDocument doc, string reason): belgeyi bütünüyle değiştirir, TEK geri alma adımı olur (geri al → önceki belge), Changed olayı.
  Dış değişiklik yükleme bunu kullanır; böylece LLM'in yaptığı değişiklik de Ctrl+Z ile geri alınır.
- "Kaydedildiğinden beri değişti mi?" için EditorSession.Revision zaten var; gerekiyorsa SavedRevision benzeri bir şey ekle (UI tutabilir de — sen seç, raporda yaz).
- Engine UI ve DB bilmez kuralı geçerli.

### 2) Editör (MyProject.UI\Editor\EditorForm.cs + yeni MyProject.UI\Editor\Project\ klasörü)
İş mantığı formda olmaz: dosya işlemleri, kirli durum, otomatik kayıt, izleyici → Editor\Project\ProjectController.cs (ya da benzeri adlı) sınıfta; form yalnız bağlar.
- Araç şeridine "Proje" açılır menüsü (kit RoundButton + ContextMenuStrip; temalı — ThemeToolStripRenderer varsa onu kullan): Yeni, Aç… (Ctrl+O),
  Kaydet (Ctrl+S), Farklı Kaydet… (Ctrl+Shift+S), Son projeler (en çok 8; dosyası olmayanlar gri ve tıklayınca listeden çıkarılır).
  Ekranda tek birincil düğme kuralı: Dışa Aktar birincil kalır. Son projeler listesi MyProject.UI\Settings\UserSettings.cs'e (mevcut settings.json) eklenir;
  tema alanını bozma (eski dosya okunabilmeli).
- Başlık: "<proje adı>* — Video Efekt Editörü" (* = kaydedilmemiş değişiklik). Kaydedilmemiş belge varken Yeni/Aç/pencereyi kapat → "Kaydet / Kaydetme / İptal".
- Video açıldığında proje henüz kaydedilmemişse ilk Kaydet "Farklı Kaydet" gibi davranır; varsayılan ad videonun adı, varsayılan klasör Belgeler\Video Efekt Projeleri.
- Aç: ProjectFile.Load → hata varsa EngineError listesini anlaşılır Türkçe göster (ne yanlış + ipucu). Çalışma kopyası (media.path) yoksa: sourcePath varsa
  MediaImporter ile yeniden içe aktar (mevcut ilerleme gösterimiyle), yoksa proje klasöründe aynı adlı dosyayı dene, o da yoksa "videoyu bul…" dosya seçici;
  bulunan video setMedia ile güncellenir (bir geri alma adımı) ve kullanıcıya söylenir.
- .vfxproj dosyasını pencereye sürükle-bırak = Aç (video bırakma çalışmaya devam eder).
- Otomatik kayıt: kirli belge her 60 sn'de %LOCALAPPDATA%\VideoEfektEditoru\autosave\<projeAdı>_<kısa-kimlik>.vfxproj'a (ProjectFile.Save ile; asıl dosyaya
  ASLA otomatik yazma). Temiz kapanışta/kaydedince otomatik kayıt dosyası silinir. Editör açılınca kalmış otomatik kayıt varsa (son 7 gün) "Kurtarılmış proje
  bulundu: <ad>, <tarih>. Aç / Sil / Sonra" önerilir — sormadan açma (K-026).
- Dış değişiklik (FileSystemWatcher, açık projenin dosyası): 300 ms debounce; dosya kilitliyse 3 kez 200 ms arayla dene. Kendi kaydımızı tanı (yazdığımız içeriğin
  SHA-256'sı ile karşılaştır) ve yok say. Belge kirli değilse sessizce ReplaceDocument("dış değişiklik") + durum çubuğunda "Proje dosyası dışarıda değişti,
  yeniden yüklendi (Ctrl+Z geri alır)". Kirliyse sor: "Dosyadaki sürümü yükle / Benimkini koru". Bozuk dosya yazılırsa (Parse hatası) belge değişmez, hata durum
  çubuğunda; sonraki geçerli yazımda yüklenir. Kafa konumu ve seçili öğe (hâlâ varsa) korunur. FileSystemWatcher olayı havuz iş parçacığında gelir → UI'ya Invoke.
- Kısayollar ProcessCmdKey'deki mevcut kalıpla.

### 3) Testler
- EngineSandbox (sahibisin): sourcePath gidiş-dönüş; sourcePath'siz eski JSON aynen açılıyor; ReplaceDocument tek geri alma adımı, Redo; setMedia sourcePath.
- EditorUiSandbox (sahibisin): kaydet → yeni form → aç → DescribeProject aynı; kirli bayrağı (komut sonrası *, kayıt sonrası yok); dış değişiklik: başka bir
  ProjectDocument'ı ProjectFile.Save ile dosyaya yaz → ≤ 2 sn içinde editör belgesi onu gösteriyor ve Ctrl+Z eskiye dönüyor; kendi kaydı yeniden yükleme
  tetiklemiyor (yükleme sayacı değişmez); bozuk JSON yazılınca belge değişmiyor; otomatik kayıt dosyası oluşuyor (zamanlayıcıyı testte kısalt) ve kurtarma
  önerisi geliyor (iletişim kutusunu test kancasıyla otomatik yanıtla — gerçek MessageBox testte açılmasın); çalışma kopyası silinmiş projede sourcePath'ten
  yeniden içe aktarma (küçük lavfi testsrc2 videosuyla, 2 sn 320x180). Proje menüsü koyu ve açık temada screen_*.png (tools\Shared\ScreenCapture) yaz.
- ÖNEMLİ: G29/G30/G28 aynı anda ~28 yerleşik efekt ekliyor. EditorUiSandbox'taki küçük resim bekleme süreleri (Pump(..., 5000) gibi) sabit 16 karta göre;
  BuiltInCount'a orantılı yap (ör. 5000 + 250·BuiltInCount ms) ki 44 kartta sahte KALDI olmasın.

## Hedef değerler
- 1 dakikalık projede Kaydet ≤ 100 ms (UI donmaz). Dış değişiklik yükleme dosya yazımından ≤ 1 sn sonra görünür (testte ≤ 2 sn kapı).
- Otomatik kayıt aralığı 60 sn, kurtarma penceresi 7 gün, son projeler 8.

## Bitti sayılır
- [ ] check.ps1 çıkış 0 (paralel sahte KALDI'ları tek başına yeniden koşuyla ayır)
- [ ] Yukarıdaki EngineSandbox ve EditorUiSandbox kontrolleri GEÇTİ
- [ ] vfxcli ile yazılmış bir .vfxproj editörde açılıyor; editörün kaydettiği dosya `vfxcli describe` ile okunuyor
- [ ] Hocanın formlarına ve ana menüye dokunulmadı; uygulama açılıyor, login geliyor

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, "Bitti sayılır" ✅/❌, check.ps1 özeti, `git status --short`, sorunlar, tahmin yürüttüğün
noktalar, BM'den istekler, ve öğrenciye 3–6 cümlelik "Ne öğrendik?" (atomik kayıt, dosya izleme ve neden geri alınabilir yükleme).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Kendi kaydını yok sayma gerçekten içerik özetiyle mi? Watcher olayı UI iş parçacığına Invoke ediliyor mu? Kapanışta watcher/zamanlayıcı dispose.
- Kurtarma "sormadan açma" mı? Asıl dosyaya otomatik yazım yok mu?
- EditorForm'a iş mantığı sızmış mı (dosya I/O formda mı)?
- G31 (MCP) bu özelliğe yaslanıyor: MCP dosyayı yazınca editör yüklüyor — inceleme sonrası elle dene.

---

## WORKER RAPORU

**Değişen / yeni dosyalar (yalnız G26 sahipliği)**
- `MyProject.Engine\ProjectDocument.cs` — `MediaRef.SourcePath` (isteğe bağlı orijinal video).
- `MyProject.Engine\ProjectDocument.Json.cs` — `media.sourcePath` yazılır (yoksa `null`), okunurken isteğe bağlı; schemaVersion 1 kaldı, ProjectMigrations'a dokunulmadı.
- `MyProject.Engine\Commands\CommandRegistry.cs`, `EffectCommands.cs` — setMedia'ya isteğe bağlı `sourcePath` (şemada açıklamalı).
- `MyProject.Engine\EditorSession.cs` — `ReplaceDocument(doc, reason)` (tek geri alma adımı, Redo, Changed; derin kopya) + `ResetDocument(doc, reason)` (Yeni/Aç: geçmişi siler).
- `MyProject.UI\Editor\Project\ProjectController.cs` (yeni) — Yeni/Aç/Kaydet/Farklı Kaydet, kirli durum, son projeler, otomatik kayıt + kurtarma, FileSystemWatcher (300 ms debounce, kilitliyse 3×200 ms, SHA-256 ile kendi yazımını tanıma), kayıp videoyu bağlama (sourcePath → proje klasöründe aynı ad → "videoyu bul…").
- `MyProject.UI\Editor\Project\ProjectDialogs.cs` (yeni) — `IProjectDialogs` (test kancası) + gerçek uygulama (temalı "Kaydet / Kaydetme / İptal" ve "Dosyadaki sürümü yükle / Benimkini koru" kutusu, dosya seçiciler).
- `MyProject.UI\Editor\EditorForm.cs` — "Proje ▾" düğmesi + temalı ContextMenuStrip (Yeni, Aç… Ctrl+O, Kaydet Ctrl+S, Farklı Kaydet… Ctrl+Shift+S, Son projeler), başlık `<ad>* — Video Efekt Editörü`, .vfxproj sürükle-bırak, kapanış sorusu, durum çubuğunda kurtarma önerisi, `ImportWithProgressAsync` (video içe aktarma ilerlemesi ayrıldı) ve `SyncPlayerMedia` (media.path değişince oynatıcıyı yeniden açar).
- `MyProject.UI\Settings\UserSettings.cs` — `recentProjects` (en çok 8); her yazım dosyadaki diğer alanları korur (eski `{"theme":..}` dosyası okunur; SaveTheme artık son projeleri silmiyor).
- `tools\EngineSandbox\Program.cs` — T20 (19 kontrol) + T05'teki "rgbsplit" beklentisi esnetildi (15 kodluk ipucu listesinde efekt sayısı arttıkça yer almıyordu).
- `tools\EditorUiSandbox\Program.cs` — 30–38 bölümleri (proje testleri), küçük resim beklemeleri `ThumbWaitMs = taban + 250·BuiltInCount`, başlık kontrolü yeni biçime; G28–G30 yüzünden kırılan iki kütüphane kontrolü (gruplara "Işık" eklendi; "SARS" artık "Dönme Sarsıntısı"nı da buluyor) esnetildi.

**Bitti sayılır**
- ❌/✅ check.ps1 çıkış 0 — son koşuda derleme ✅, **12/13 sandbox GEÇTİ**; yalnız EffectsSandbox KALDI: `lightleak/shockring/speedlines/sparks: altın kare yok` + `sparks: koyu karede ışık` → G28'in yarım işi (G26 ile ilgisiz). İlk koşuda derleme, başka worker'ların takılı iki EffectsSandbox sürecinin DLL kilidi yüzünden (MSB3027) kalmıştı; süreçler bitince yeniden koşuldu.
- ✅ EngineSandbox (129) ve EditorUiSandbox (231) TÜM KONTROLLER GEÇTİ (tek başına da, check.ps1 içinde de).
- ✅ vfxcli ile yazılmış .vfxproj editörde açılıyor (vfxcli de `ProjectFile.Save` kullanıyor; sandbox §33 aynı yolla yazılan dosyayı ≤ 2 sn'de yüklüyor; sourcePath'siz eski JSON EngineSandbox'ta açılıyor). Editörün kaydettiği `demo.vfxproj` → `vfxcli describe` ile okundu (2 efekt, 7 işaret).
- ✅ Hocanın formlarına/ana menüye dokunulmadı; `MyProject.UI.exe` açılıyor, ilk pencere "Kullanıcı Girişi".

**Ölçülen hedefler**: Kaydet 36 ms (1 dk değil, 2 sn'lik küçük projede); dış değişiklik yazımdan 365 ms sonra belgede; otomatik kayıt 60 sn, kurtarma 7 gün, son projeler 8.

**git status --short (benim dosyalarım)**: `M MyProject.Engine/{Commands/CommandRegistry.cs, Commands/EffectCommands.cs, EditorSession.cs, ProjectDocument.Json.cs, ProjectDocument.cs}`, `M MyProject.UI/Editor/EditorForm.cs`, `M MyProject.UI/Settings/UserSettings.cs`, `M tools/EditorUiSandbox/Program.cs`, `M tools/EngineSandbox/Program.cs`, `?? MyProject.UI/Editor/Project/`. (Ağaçtaki diğer değişiklikler diğer worker'ların.)

**Kararlar / tahmin yürüttüğüm noktalar**
- Kirli durum UI'da (ProjectController) tutuluyor; Engine'e SavedRevision eklemedim. Ölçüt Revision değil, "belge JSON'u ≠ son kaydedilen/yüklenen JSON": Geri Al ile kayıtlı hâle dönülünce yıldız kalkar.
- Aç/Yeni için `ResetDocument` ekledim (geçmişi siler: önceki projeye Ctrl+Z ile dönülmesin). Dış değişiklik ise `ReplaceDocument` (geri alınabilir).
- Kapanışta soru yalnız kullanıcı kapatınca (SC_CLOSE: X, Alt+F4, görev çubuğu) ve ApplicationExitCall/FormOwnerClosing'de sorulur. Kodla `Close()` sormaz: ShaderUiSandbox/TimelineSandbox kirli EditorForm'u kodla kapatıyor, modal kutu onları kilitlerdi. Soru sorulmadan kirli kapanırsa otomatik kayıt kurtarma için kalır.
- Kurtarma önerisi modal pencere değil, **durum çubuğunda** "Kurtarılmış proje bulundu: ad, tarih. Aç / Sil / Sonra" bağlantıları (sormadan açmaz, ama başka sandbox'larda gerçek %LOCALAPPDATA%'da kayıt kalmışsa onları da kilitlemez). Test kancası: `EditorForm.AnswerRecoveryAsync`.
- Kurtarılan proje dosyasız + kirli açılır (ilk Kaydet yol sorar); otomatik kayıt dosyasında asıl .vfxproj yolu yok (biçime alan eklemedim).
- Yeniden içe aktarılan çalışma kopyası önbellek anahtarı kaynaktan türediği için çoğu zaman aynı yola düşer → belge dosyayla aynı kalır (kirli olmayabilir); setMedia yine tek geri alma adımı.
- Dış değişiklik media.path'i olmayan bir dosyaya çevirirse dosya seçici AÇILMAZ (yalnız sourcePath / proje klasörü denenir; LLM yazarken pencere fırlamasın).
- `ProjectFile.Save` her üzerine yazışta `.bak` bırakıyor; editör kendi kaydından ve otomatik kayıttan sonra .bak'ı siliyor (ProjectFile'ın davranışını değiştirmedim).

**BM'den istekler**
- `vfxcli new` (G32) `setMedia`'ya `sourcePath`'i vermiyor (`"sourcePath": null` yazıyor) → çalışma kopyası silinirse editör videoyu yeniden üretemez. `new`/`import` orijinal yolu geçsin; docs\VFXCLI.md'ye `media.sourcePath` ve canlı yükleme ("dosya = API") eklensin.
- Biçim belgesinde (`docs\`) .vfxproj'un `media.sourcePath` alanı yok; hangi belgeye gideceğine BM karar versin.
- Oynatma çubuğundaki "Oynat" da Primary; ekranda iki birincil düğme oluyor (G26 öncesi durum). Testimi araç şeridiyle sınırladım.

**Ne öğrendik?** Atomik kayıt: dosyayı önce yan dosyaya yazıp geri okuyarak doğruluyor, sonra tek hamlede yerine koyuyoruz; böylece elektrik kesilse bile diskte ya eski ya yeni sağlam dosya kalıyor, yarım dosya hiç kalmıyor. Dosya izleme: FileSystemWatcher bir yazım için birkaç olay atar ve olayları başka iş parçacığında verir; bu yüzden olayları UI'ya taşıyıp 300 ms susunca bir kez bakıyoruz, kilitliyse kısa aralıkla yeniden deniyoruz. Kendi kaydettiğimizi içeriğin SHA-256 özetiyle tanıyoruz, yoksa her Ctrl+S kendini "dış değişiklik" sanırdı. Dışarıdan gelen değişikliği komut gibi tek geri alma adımı olarak yüklemek, LLM ya da vfxcli yanlış bir şey yazsa bile kullanıcının Ctrl+Z ile güvenle geri dönebilmesini sağlıyor. Dosyanın kendisi böylece bir "API" oluyor: editör, komut satırı ve yapay zekâ aynı belgeyi düzenliyor.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay. BM strict check.ps1 (tek başına, 2026-10-24): çıkış 0, 13 sandbox, ~5,5 dk. Kod: dosya I/O ve izleyici ProjectController'da (formda değil), watcher BeginInvoke ile UI'ya, kendi yazımı SHA-256 ile tanınıyor; ReplaceDocument tek geri alma, ResetDocument geçmişi siler. Açık: "Oynat" da Primary (2 birincil düğme, G26 öncesi) → sağlamlaştırma listesi; .vfxproj biçim belgesi (media.sourcePath) yok → G32-b VFXCLI.md'ye "Proje dosyası = API" ekledi.
