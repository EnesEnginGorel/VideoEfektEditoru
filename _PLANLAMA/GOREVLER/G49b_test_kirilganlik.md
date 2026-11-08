# G49-b / G39-b — Test kırılganlıkları

## WORKER RAPORU

Yalnız test kodu değişti; ürün koduna dokunulmadı. Commit atılmadı.

### Ne değişti
- **(a) bağıl zaman** (`tools\EditorUiSandbox\G49Tests.cs`): `ProjectCard.RelativeTime(when, now)` zaten `now` parametresi alıyor; test artık `DateTime.Now` yerine sabit öğlen `2026-06-15 12:00` kullanıyor ("2 saat önce" gece yarısında "dün" olmuyor; kontrol artık tam `"2 saat önce"` bekliyor). Yeni `bilerek-boz:` kontrolü: 23:00 → 01:00 çiftinin "saat önce" OLMADIĞINI (= eski testin neden düştüğünü) ve sabit saatte geçtiğini doğrular.
- **(b) G49-5 Kaydet gerçek tık** (aynı dosya): yeni `TryPlaceCursor(Point)` imleci `SetCursorPos` ile düğmenin ortasına taşır, `Cursor.Position` ile doğrular; tıktan sonra imleç eski yerine döner. `bilerek-boz:` kontrolü: ekran dışı (-32000,-32000) konuma taşıma "başarısız" sayılmalı. İmleç yerleştirilemezse (kilitli ekran) BİLGİ yazılır, "gerçek tık" iddiası yazılmaz.
- **(c) PresetUiSandbox 13e** (`tools\PresetUiSandbox\Program.cs`): sabit `Thread.Sleep(100)` + `PendingCount` bekleyişi yerine, son sonucun referansla (amplitude 20, ayrı çizicide üretilmiş) bayt bayt eşleşmesini bekleyen yoklama (5 ms aralık, ≤ 5 sn). Eski hata: `PendingCount==0` iken son iş hâlâ çiziliyor olabilirdi. `bilerek-boz (13e):` kontrolü: bayat sonuç (amplitude 1) referansla eşleşmez.

### Test sonuçları
- PresetUiSandbox: `TÜM KONTROLLER GEÇTİ (118)`, çıkış 0 (13e: Ready 2 kez).
- EditorUiSandbox: `TÜM KONTROLLER GEÇTİ (879)`, çıkış 0.
- Derleme sorunu yaşanmadı. check.ps1 koşulmadı (görev gereği).

### Kararlar
- Editör penceresi bu sandbox'ta `(-32000,-32000)` ekran dışında açılıyor; fiziksel imleç oraya hiç yerleştirilemez, yani G49-5'in fiziksel-imleç dalı bu düzenekte hep BİLGİ ile atlanır. Sahte GEÇTİ yazmamak için bu durumda kontroller "(mesaj tıkı, fiziksel imleçsiz)" etiketiyle, yalnız pencere mesajı tıkıyla (imleçten bağımsız, deterministik) doğrulanır. Editörü ekrana almak (görünür pencere) testi daha az sessiz yapardı ama diğer testleri ve kullanıcı ekranını etkilerdi; yapılmadı. İstenirse sonraki iş.
- Düzenlenen dosyalar: `tools\EditorUiSandbox\G49Tests.cs`, `tools\PresetUiSandbox\Program.cs`.
