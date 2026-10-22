# G09 · Paket CRUD ekranı (Packs + PackItems)

| Alan | Değer |
|---|---|
| Dalga | 4 |
| Bağımlılık | G08 ✅, G03 ✅ (commit c965246) |
| Boyut | orta |
| Durum | ✅ |

> "Asla kesilmeyecek" CRUD ekranlarından ikincisi. G07 ile aynı anda yürür. Paketi editöre yerleştirme G10'da.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku — özellikle "Arayüz (WinForms) kuralları". Bu promptla çelişirse bu prompt geçerlidir.
- ÖRNEK ALACAĞIN ekranlar (aynı stil, aynı kalıp — oku, DEĞİŞTİRME): C:\Proje\MyProject.UI\Presets\PresetManagerForm.cs ve PresetEditForm.cs;
  test kalıbı C:\Proje\tools\PresetUiSandbox\Program.cs.
- Kullanacağın hazır kod (oku, DEĞİŞTİRME): MyProject.BLL\PackService.cs (GetPacks, GetPack, SavePack, DeletePack), EffectPresetService.cs
  (GetPresets), MyProject.Entities\Pack.cs, PackItem.cs, EffectPreset.cs, MyProject.Effects\PresetValues.cs (zarf süresi için), MyProject.UI\UiTheme.cs,
  MainMenuExtras.cs.
- Aynı anda G07 worker'ı çalışıyor: MyProject.UI\Editor\ ve tools\EditorUiSandbox. Onlara dokunma. Derleme ya da check.ps1 onun yarım işi
  yüzünden kalırsa raporda belirt. sln'ye proje eklerken önce/sonra `dotnet sln MyProject.sln list` (yalnız sen ekliyorsun).

## Görev
Kullanıcının paketlerini ("Darbe" = shake + flash + 250 ms sonra küçük bir shake gibi, zamanlamalı preset grupları) listeleyip arayabileceği,
oluşturup düzenleyebileceği, silebileceği SADE AMA TAM ÇALIŞIR ekran. İş mantığı formda YOK: doğrulama (ad, aralıklar, en az 1 öğe, sahiplik,
tohum atama, audit) PackService'te; form yalnız onu çağırır ve Success/Message'ı gösterir. Renk/yazı tipi/boşluk YALNIZ UiTheme'den
(sabit Color.FromArgb / new Font / sihirli piksel YOK; eksik değer için mevcutların katlarını kullan). Formlar Designer dosyasız, kodla;
MyProject.UI.csproj'a DOKUNMA. Sınıflar public.

## Yapılacaklar (MyProject.UI\Packs\ klasörü)
1. PackEditForm : Form (diyalog) — yeni / düzenleme / kopya (PresetEditForm kalıbı):
   - Ad (TextBox), Açıklama (çok satırlı, en çok 500), altında ÖĞELER tablosu (DataGridView, düzenlenebilir):
     Sıra · Preset (ComboBox sütunu: kullanıcının presetleri "Ad · efekt") · Gecikme ms (offsetMs, 0..60000) · Şiddet (0..4) · Karışım (0..1)
     · Tohum (0 = kayıtta rastgele atanır; 0..16777215) · Bitiş ms (salt okunur: offset + presetin zarf süresi attack+hold+decay).
   - Düğmeler: "Öğe Ekle" (ilk preset, offset 0, şiddet 1, karışım 1, tohum 0), "Öğe Sil", "Yukarı", "Aşağı" (Sıra = liste sırası),
     altta "Kaydet", "Vazgeç". Kullanıcının hiç preseti yoksa: "Önce Presetlerim ekranından preset oluşturun." uyarısı, Öğe Ekle devre dışı.
   - Toplam süre etiketi: "Paket süresi: 0.583 sn" (öğelerin en büyük Bitiş ms'i). Bu hesap formda değil, küçük bir statik yardımcıda:
     MyProject.UI\Packs\PackTiming.cs — EndMs(offsetMs, ParamValuesJson) ve TotalMs(...) (zarfı PresetValues ile değil, JSON'dan
     envelope.attackMs/holdMs/decayMs okuyarak; eksikse 0). Test edilebilir olsun.
   - Hücreye geçersiz sayı yazılırsa (DataError) hücre eski değerine döner ve durum satırında "Gecikme 0..60000 ms olmalı" gibi mesaj.
   - Kaydet → PackService.SavePack(pack, items in grid order); Success değilse Message'ı göster, diyalog açık kalır.
   - Test için public: bool TrySave(out string message); DataGridView ItemsGrid; void AddItem(int presetId, int offsetMs, double intensity,
     double mix, int seed); string TotalText.
2. PackManagerForm : Form — liste ekranı (PresetManagerForm kalıbı):
   - Arama kutusu (300 ms gecikmeli GetPacks(search)), "Yeni", "Düzenle", "Kopyala", "Sil", "Yenile".
   - DataGridView (salt okunur): Ad · Öğe sayısı · Açıklama (ilk 60 karakter) · Güncellenme. Çift tık = Düzenle.
     Boş liste: "Henüz paketiniz yok — 'Yeni' ile başlayın." etiketi.
   - Seçili paketin öğeleri altta salt okunur ikinci tabloda (Preset · Gecikme · Şiddet · Karışım) — "paketin içinde ne var" bir bakışta.
   - Kopyala: öğeleriyle birlikte, ad "<ad> (kopya)"; tohumlar KOPYALANIR (aynı desen).
   - Sil: onay ("'X' paketi silinsin mi? Presetler silinmez.") → DeletePack.
   - Test için public: ReloadList(string search = null), RowCount, SelectById(int), Func<string,bool> Confirm, DeleteSelected(),
     int DetailRowCount.
3. Ana ekranlara bağlanma: UserMainForm.cs ve AdminMainForm.cs kurucusunun SONUNA, mevcut "Presetlerim" ve "Video Editörü" satırlarının
   ARDINDAN tek satır: MainMenuExtras.AddButton(this, "Paketlerim", (s, e) => new MyProject.UI.Packs.PackManagerForm().Show());
   Designer.cs'lere ve bu formların başka yerine dokunma.

## tools\PackUiSandbox (YENİ konsol, net48 x64, argümansız, [STAThread]; check.ps1 kendiliğinden bulur; iki çözüme ekle)
- DB test kullanıcıları "packui.sandbox@example.com" ve "packui.sandbox.b@example.com" (IsActive = 0; PresetUiSandbox'taki kalıp);
  başta ve sonda YALNIZ bu kullanıcıların PackItems/Packs/EffectPresets verisini parametreli SQL ile sil. CurrentSession.Start/Clear.
- Hazırlık: BLL ile 3 preset (shake amplitude 40 zarf 40/0/300; flash zarf 33/0/250; wave).
- Kontroller (GEÇTİ/KALDI; sonda "TÜM KONTROLLER GEÇTİ"; çıkış 0/1):
  1. PackTiming: offset 250 + shake (40+0+300) → EndMs 590; zarfsız JSON → offset kadar; TotalMs üç öğede en büyük.
  2. PackEditForm yeni: "UI Darbe" = shake@0, flash@0 (şiddet 0.6), shake@250 (şiddet 0.5, karışım 0.8) → TotalText "0.590 sn" → TrySave true;
     DB'de 3 öğe, SortOrder 0,1,2, tohumlar 0 değil (BLL atadı).
  3. Aynı adla ikinci paket → TrySave false, mesaj "zaten var" (ya da BLL'nin verdiği eşdeğer mesaj — raporda yaz).
  4. Öğesiz paket → TrySave false, mesaj "en az 1 öğe".
  5. Şiddet 5 (aralık dışı) → TrySave false, mesajda öğe ve alan adı geçiyor; DB değişmedi.
  6. Düzenleme: paketi aç → 3 öğe, "Aşağı" ile 1. öğeyi 2. sıraya taşı, kaydet → DB'de sıra değişti; tohumlar korunmuş.
  7. PackManagerForm: RowCount; ReloadList("darbe") → 1; ReloadList("%") → 0; seçili paket DetailRowCount = 3.
  8. Kopyala → yeni paket "UI Darbe (kopya)" 3 öğe, tohumlar kaynakla aynı.
  9. Sil (Confirm sahte true) → paket ve öğeleri gitti, presetler duruyor.
  10. B kullanıcısının paketi A'nın listesinde görünmez; A, B'nin paket kimliğiyle PackEditForm açamaz (anlaşılır hata).
  11. Preseti olmayan kullanıcı (B, presetsiz) → PackEditForm'da Öğe Ekle devre dışı + uyarı metni.
  12. Ekran dışı PNG (formu Opacity 0 ile Show edip DrawToBitmap — PresetUiSandbox'taki yöntem): pack_list.png (2 paket, biri seçili, detay dolu),
      pack_edit.png (3 öğeli). Boş değil (std sapma > 5). Yollarını bas.
  13. UserMainForm'u (CurrentSession ile) ekran dışı çiz → main_buttons.png; "Presetlerim", "Video Editörü", "Paketlerim" düğmeleri var
      (Controls içinde metinle ara).

## DOKUNMA
- BLL, DAL, Entities, Effects, Engine, Database — eksik servis metodu bulursan raporda yaz, ekleme.
- MyProject.UI.csproj, UiTheme.cs, MainMenuExtras.cs, MyProject.UI\Presets\, MyProject.UI\Editor\ (G07), hocanın formlarında kurucudaki tek satır dışı.
- _PLANLAMA\ içinde yalnız bu görev dosyasının "WORKER RAPORU" bölümü. git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (PackUiSandbox dahil); PackUiSandbox 1–13 GEÇTİ, ikinci çalıştırmada da (temizlik doğru)
- [ ] pack_list.png, pack_edit.png, main_buttons.png yazıldı; yolları raporda; kendin bakıp "binme/kesik metin yok" teyidi
- [ ] grep: Packs\ altında SQL yok; Color.FromArgb / new Font( yok

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, PackUiSandbox çıktısı, PNG yolları,
`git status --short`, tahminlerin, ve öğrenciye "Ne öğrendik?" (3–6 cümle: çoka-çok ara tablo PackItems neden kendi kimliğine sahip;
neden tohum kayıtta atanıp saklanıyor; transaction'ın paket+öğe kaydındaki rolü).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- PNG'lere bak; gerçek oturumla Presetlerim → Paketlerim akışını öğrenciye "nasıl denerim" listesine ekle.
- G10 (zaman çizgisi): editörde "Paket:" seçici + yerleştir (GetPackPlacementJson + atMs → placePack), işaretler, öğe çubukları.
- Öğrenci notu: worker effort'u — başlattıktan sonra get_session ile doğrula (oturumum medium'dayken start_session high'ı medium'a kırpıyor).

---

## WORKER RAPORU
**Eklenen dosyalar:** `MyProject.UI\Packs\PackTiming.cs`, `PackEditForm.cs`, `PackManagerForm.cs`; `tools\PackUiSandbox\{PackUiSandbox.csproj, Program.cs}` (MyProject.sln + .slnx'e eklendi).
**Değişen:** `UserMainForm.cs`, `AdminMainForm.cs` — kurucunun sonuna "Paketlerim" satırı (yalnız 1'er satır). BLL/DAL/Entities/Effects/Engine/Database/UiTheme/csproj'a dokunulmadı.

**Bitti sayılır**
- ✅ PackUiSandbox 1–13 GEÇTİ (14 kontrol; 12 ve 13'ün PNG'leri dahil), art arda 2 çalıştırmada da (temizlik doğru); check.ps1 içinde de GEÇTİ.
- ✅ PNG'ler yazıldı, baktım: binme / kesik metin yok.
  - `C:\Users\Gly\AppData\Local\Temp\PackUiSandbox\pack_list.png`
  - `C:\Users\Gly\AppData\Local\Temp\PackUiSandbox\pack_edit.png`
  - `C:\Users\Gly\AppData\Local\Temp\PackUiSandbox\main_buttons.png`
- ✅ grep: `Packs\` altında SQL / `Color.FromArgb` / `new Font(` yok.
- ❌ **check.ps1 çıkış 0 DEĞİL** (çıkış 1). Kalanlar: EditorUiSandbox (1 kontrol: "ortalama kare süresi ≤ 33 ms (78.7)"), EffectsSandbox ve RenderSandbox (yalnızca ms/kare **performans eşikleri**: örn. "shake 1080p 155 ms/kare ≤ 100", "ms/kare 400 sınır 150"). Üçü de zaman ölçümü; derleme hatası yok, benim kodumla ilgisi yok. Aynı anda G07 worker'ı ve benim sandbox/derleme çalışmam makineyi yükledi (EffectsSandbox 247 sn sürdü) → büyük olasılıkla yük kaynaklı; G07 bitince yeniden çalıştırılmalı. Derleme, EngineSandbox, LibrarySandbox, VideoSandbox, PresetUiSandbox, PackUiSandbox GEÇTİ.

**PackUiSandbox çıktısı (özet):** 1 PackTiming 590 · 2 yeni paket (TotalText "0.590 sn", SortOrder 0,1,2, tohumlar atanmış) · 3 aynı ad → BLL mesajı `'UI Darbe' adlı bir paketiniz zaten var…` · 4 öğesiz → "en az 1 öğe" · 5 şiddet 5 → `Öğe 1 (UI Sert Shake): Intensity = 5 geçersiz; 0..4…` · 6 düzenleme+Aşağı, tohumlar korundu · 7 liste/arama/detay 3 · 8 kopya tohumlar aynı · 9 sil · 10 başka kullanıcı → `Kayıt bulunamadı ya da erişim izniniz yok.` · 11 presetsiz → Öğe Ekle kapalı + uyarı · 12 PNG std 47.1 / 33.6 · 13 ana ekran düğmeleri. **TÜM KONTROLLER GEÇTİ (14)**.

**git status --short (benim dosyalarım):** ` M MyProject.UI/AdminMainForm.cs`, ` M MyProject.UI/UserMainForm.cs`, ` M MyProject.sln`, ` M MyProject.slnx`, `?? MyProject.UI/Packs/`, `?? tools/PackUiSandbox/` (diğer değişiklikler G07'ye / başmühendise ait).

**Tahminler / kararlar**
- Test API'si: `PackEditForm(Pack)` (PackId≠0 → servisten yükler; yüklenemezse `LoadError`, Kaydet/Öğe Ekle kapanır), `MoveItem(row, delta)` ("Aşağı/Yukarı" düğmeleri bunu çağırır), `StatusText`, `AddItemEnabled`, `PackName`; `PackManagerForm.BuildCopy(Pack)` statik (kopya taslağı, tohumlar aynı).
- Form hücre aralığı gecikme için 0..60000 (görev metnine uydum); BLL 600000'e kadar kabul ediyor. Hücre geçersizse eski değere döner + durum satırında mesaj.
- Eksik servis metodu yok. Hata ayıklarken bulduğum tuzak: `Rows.Add` sırasında `SelectionChanged` tetiklenir ve `Tag` henüz atanmamıştır → `(int)null` istisnası modal hata penceresi açıp test sürecini kilitledi; `_reloading` bayrağı + `Tag is int` denetimiyle çözüldü. (`PresetManagerForm` aynı kalıbı kullanıyor ama SelectionChanged'e bağlı olmadığı için etkilenmiyor.)
- Kullanıcı elle yazım denetimi (`CellValidating`) sandbox'ta otomatik sınanmadı (yalnız el ile/PNG); kayıt yolundaki doğrulama BLL'de ve sınandı.

**Ne öğrendik?** Paket ile preset çoka-çok ilişkidir (bir paket çok preset, bir preset çok pakette); bu yüzden ara tablo PackItems var ve kendi kimliği + gecikme/şiddet/karışım/tohum gibi "bu pakette bu presetin ayarı" alanlarını taşır; aynı preset bir pakette iki kez farklı gecikmeyle geçebilir. Tohum 0 ise kayıtta bir kez rastgele atanıp saklanır; böylece paketi her yerleştirişte/dışa aktarışta aynı desen çıkar (belirlenimlilik), rastgelelik yalnızca kayıt anında olur. Paket + öğeleri tek transaction'da kaydedilir: yarıda hata olursa ya hepsi yazılır ya hiçbiri — öğesiz yarım paket ya da silinmiş-yeniden-eklenmemiş öğeler kalmaz. Silmede öğeler CASCADE ile gider ama presetler korunur.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- PackUiSandbox 14/14 (BM koşusunda da GEÇTİ). Raporundaki check.ps1 çıkış 1 yalnız hız kapılarıydı: makine yüklüydü (G07 + öğrencinin açık
  MyProject.UI'si + ffmpeg); RenderSandbox tek başına 56 ms/kare ile geçti → hız kapıları G07-b'de VFX_PERF_STRICT bayrağına bağlanıyor.
- pack_list.png, pack_edit.png'ye baktım: düzgün; öğe tablosunda preset ComboBox'ı, Bitiş ms, "Paket süresi: 0.590 sn"; listede altta öğe detayı.
- Kod: Packs\ altında SQL/sabit renk yok; süre hesabı PackTiming'de (test edilebilir). SelectionChanged + Rows.Add tuzağını bulup çözmüş (iyi).
- Not: form gecikmeyi 0..60000 ile sınırlıyor, BLL 600000'e kadar kabul ediyor — tutarlı olmalı; G10'da paket yerleştirme ile birlikte tek değer seç.
