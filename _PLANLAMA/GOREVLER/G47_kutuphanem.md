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
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G47-b)
