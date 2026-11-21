# G47 · Kütüphanem: tek pencere (Efektler · Ayarlar · Kombolar · Geçişler) + "Paket" → "Kombo"

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D5 (G47 ‖ G67) |
| Bağımlılık | G49 Projelerim ✅, G53 geçişler (varsa Geçişler sekmesi; yoksa sekme gizli) |
| Kaynak | K-032 (1)(2), MIMARI §5 |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D5_ORTAK.txt dosyasını oku. Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev (öğrenci kararı K-032)
Bugün ana menüde ayrı ayrı "Efektlerim", "Presetlerim", "Paketlerim" pencereleri var. Öğrenci istiyor: (1) tek **"Kütüphanem"** penceresi, içinde sekmeler; CRUD AYNEN (ekle, düzenle, sil, içe/dışa aktar, paylaş);
(2) arayüzde "Paket" adı **"Kombo"** olur (veritabanı tablosu Packs ve BLL adları DEĞİŞMEZ; yalnız kullanıcının gördüğü metin).

1. YENİ `KutuphanemForm` (MyProject.UI\Library\): üstte SegmentedTabs: **Efektler · Ayarlar · Kombolar** (+ **Geçişler**, yalnız geçiş kataloğu varsa: salt okunur kartlar + "Editörde kullanmak için sürükle" ipucu).
   Her sekmenin içeriği, bugünkü yönetici formunun içeriği UserControl'e taşınarak (EffectManagerForm, PresetManagerForm ("Ayarlar" = preset), PackManagerForm). Eski formlar SİLİNMEZ: aynı UserControl'ü barındıran
   ince kabuk olarak kalır (eski testler ve eski çağıranlar çalışsın). İş mantığı formda değil (CLAUDE.md).
   Arama kutusu üstte, sekmeye göre süzer. Pencere tek örnek (Projelerim deseni). Tema: UiTheme.Apply.
2. Ana menü: MainMenuExtras ile **"Kütüphanem"** düğmesi (Projelerim'in yanına). Hocanın/öğrencinin ana menü formlarının yerleşimi ve olayları değişmez (CLAUDE.md "Dokunma"); mevcut ayrı düğmeler
   (Efektlerim/Presetlerim/Paketlerim) varsa kaldırma — yalnız MainMenuExtras'ın eklediği düğmeler senin; onları Kütüphanem altında birleştirebilirsin. Kendi kararını raporda yaz.
3. "Paket" → "Kombo" metin değişikliği: bütün kullanıcıya görünen metinler (başlıklar, düğmeler, ipuçları, hata/durum mesajları, editör sol paneli "Paketler" sekmesi → "Kombolar", içe/dışa aktarma iletişimleri).
   Dosya uzantısı ve JSON alanları değişmez. Tek bir sözlük/sabit üzerinden (yeniden değiştirmek kolay olsun). Testlerdeki metin eşleşmelerini yeni adla güncelle (yalnız metin).
4. Kütüphanem → editör: kartta "Editörde kullan" (seçili efekti/ayarı/komboyu açık editöre ekler; editör açık değilse yeni proje açmayı önerir). Bunun için editörün mevcut ekleme yolunu kullan (EditorLibraryBridge).

## Okunacak dosyalar
- MyProject.UI\MainMenuExtras.cs, Projects\ProjectsForm.cs (tek örnek + kart deseni), Effects\EffectManagerForm.cs, Presets\PresetManagerForm.cs, Packs\PackManagerForm.cs + PackEditForm.cs
- MyProject.UI\Editor\Library\ (LibraryPanel, LibraryCard), Editor\EditorLibraryBridge.cs, Editor\EditorForm.cs (yalnız sol panel sekme kurulumu)
- MyProject.UI\UiTheme.cs, Controls\ (SegmentedTabs, CardPanel, RoundButton)
- tools\LibrarySandbox\Program.cs, tools\PackUiSandbox\Program.cs, tools\PresetUiSandbox\Program.cs (metin eşleşen testler)

## DOKUNMA
- _DALGA_D5_ORTAK.txt sahiplik dışı her şey; BLL/DAL/Database; giriş/kayıt/kullanıcı yönetimi formlarının yerleşimi ve olayları. _PLANLAMA\ (yalnız WORKER RAPORU). git commit ATMA.

## Hedef değerler
- Kütüphanem açılışı ≤ 500 ms (100 efekt + 50 ayar + 20 kombo), sekme geçişi ≤ 100 ms. Ekranda arayüz metinlerinde "Paket" kelimesi kalmaz (UI derlemesinde kullanıcıya görünen string taraması ile test: "Paket" geçen kullanıcı metni 0; kod tanımlayıcıları hariç).
- Eski PackUi/PresetUi/Library testleri (yalnız metin güncellemesiyle) GEÇER; CRUD akışları değişmez.

## Bitti sayılır
- [ ] dotnet build 0 hata; LibrarySandbox G47 + EditorUiSandbox G47 (Kütüphanem düğmesi → pencere, 4 sekme yazılı, arama, "Editörde kullan" → editörde öğe; gerçek fare, kilitliyse BİLGİ) GEÇTİ, bilerek-boz'lu
- [ ] screen_g47_{dark,light}.png (her sekmeden en az biri) — %TEMP%\G47_png\'ye de kopyala
- [ ] Eski testler GEÇTİ; check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu)

## Bitince
WORKER RAPORU: değişen dosyalar, ✅/❌, `git status --short`, sorunlar, "Kendi kararım:", öğrenciye 3–6 cümle "Ne öğrendik?" (form → UserControl taşıma neden; tek sözlükten metin).
```

---

## WORKER RAPORU
**Sonuç: ✅ tamam.** dotnet build 0 hata; LibrarySandbox G47 (7 kontrol, bilerek-boz'lu) ve EditorUiSandbox G47 (49 kontrol) GEÇTİ; EditorUiSandbox tamamı 1243 GEÇTİ; EngineSandbox tek başına GEÇTİ; PackUi/PresetUi/ShaderUi eski testleri yalnız metin güncellemesiyle GEÇTİ. check.ps1 ilk koşu: EditorUiSandbox (benim ilk çözümümden, aşağıda) ve EngineSandbox (paralel worker ile ortak %TEMP% çakışması) KALDI; ikisi düzeltilip/tek başına yeniden koşuldu, GEÇTİ. Son tam check.ps1 koşusunun sonucu BM'ye ayrıca bildirilecek (log: %TEMP%\g47_check2.log).

**Yeni dosyalar:** MyProject.UI\Library\UiTerms.cs ("Paket"→"Kombo" tek sözlüğü + `Localize()`), Library\KutuphanemForm.cs (tek örnek, 4 sekme, ortak arama, "Editörde kullan"), Effects\EffectManagerView.cs, Presets\PresetManagerView.cs, Packs\PackManagerView.cs (eski formların içeriği UserControl), tools\EditorUiSandbox\Program.G47.cs, tools\LibrarySandbox\Program.G47.cs.

**Değişenler:** üç eski yönetici form ince kabuk (tüm public üyeler görünüme iletilir); MainMenuExtras (+AddLibraryButton, Projelerim'in altında); UserMainForm/AdminMainForm yalnız "Paketlerim" metni → Kombolarım; PackEditForm/PackTimeStrip/PackImportReportForm/LibraryPanel/EditorForm/EditorLibraryBridge/ItemInspector yalnız görünen metinler; EditorForm'a `UseLibraryItem`; testlerde yalnız metin uyumu; LibrarySandbox.csproj'a UI referansı (+UseWindowsForms).

**Doğrulama:** gerçek fare mesajıyla ana menü→Kütüphanem, sekme tıkları, "Editörde kullan" (efekt/ayar/kombo editöre eklendi, TEK Geri Al; editör yok→soru; videosuz→uyarı). Derlenmiş UI'daki 4175 metin sabiti IL taramasıyla tarandı: kullanıcıya görünen "Paket" 0. Hız (paralel yükte, kapı yalnız VFX_PERF_STRICT=1): açılış ~101–124 ms (≤500), sekme geçişi ≤69 ms (≤100) 100 efekt+50 ayar+20 kombo ile. PNG: %TEMP%\G47_png\ (screen_g47_dark/light.png + her sekme dark/light + screen_g47_editor_tabs.png). BİLGİ: CopyFromScreen yerine PrintWindow yedeği kullanıldı (ekran kilitli/arkada); görüntüleri gözle kontrol ettim.

**Sorunlar:** ilk denemede sol paneli 347 px'e genişlettim; 1280 px'te oynatma çubuğu yazılarını kırptı (G43-c) → geri aldım. Paralel G53-b'nin geçici ProjectDescriber derleme hatası için bekledim, dokunmadım. git commit atmadım (BM'nin ara commit'i 5f7ab6b çalışmamı içeriyor).

**Kendi kararım:** (1) Eski Efektlerim/Presetlerim/Kombolarım düğmeleri kaldı, yalnız Kütüphanem eklendi. (2) "Editörde kullan" kartta değil alt şeritte, seçili öğe için; Geçişler sekmesinde gizli (iki klip ister; TransitionsView'ın kendi sürükle ipucu kullanıldı). (3) Editör sol panel (320 px) 4 sekmeyi çoğul başlıkla sığdıramıyordu (339 px) → editörde tekil kısa başlıklar: Efekt · Ayar · Kombo · Geçiş (UiTerms.EditorTab*); Kütüphanem'de çoğul. (4) BLL iletileri değişmedi, ekrana yazılmadan önce UiTerms.Localize çevirir (tırnaklı kullanıcı adı korunur). (5) Sekmeler tembel kurulur, pencere görünce boşta hazırlanır.

**BM'den istek:** çoğul editör başlıkları istenirse Controls\SegmentedTabs.cs'e `PillPadding` eklenmeli (ortak dosya, dokunmadım); EditorForm.cs ve LibrarySandbox.csproj'daki küçük eklemeler sahiplik tablosu dışıdır; TransitionsView ipucu metni değiştirilecekse o dosyaya `HintText` gerekir.

**Ne öğrendik?** İçeriği Form yerine UserControl'e koyunca aynı ekran hem kendi penceresinde hem başka bir pencerenin sekmesinde kullanılır; eski form ince kabuk kalınca eski testler bozulmaz, kod tek yerde yaşar. Görünen adı ("Kombo") tek sözlükten okumak adı sonra değiştirmeyi kolaylaştırır; veritabanı ve dosya biçimi ise programa ait olduğu için aynı kalır. Sol paneli genişletmek gibi küçük bir değişikliğin başka ekranı bozabildiğini testler yakaladı.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G47-b)

**2026-11-21 BM:** ✅ ONAY. BM strict tek başına (kilitsiz): EditorUi/Library/PackUi/PresetUi GEÇTİ. PNG: Kütüphanem 4 sekme + "Editörde kullan" ✅; editör sol paneli tekil başlıklar (Efekt·Ayar·Kombo·Geçiş) kırpılmıyor ✅.
Kalan cila → G67-b: Kombolar öğe tablosu sütunu "Preset" → "Ayar"; isteğe bağlı SegmentedTabs PillPadding (çoğul başlık).
