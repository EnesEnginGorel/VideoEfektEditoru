# G27 · Paket dışa/içe aktarma (.pkt.json)

| Alan | Değer |
|---|---|
| Dalga | M2-1 (G26…G34 paralel) |
| Bağımlılık | M1 ✅ |
| Boyut | orta |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
Önce C:\Proje\_PLANLAMA\GOREVLER\_M2_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G27'sin.

## Görev
Kullanıcı bir paketi (ör. "Darbe: shake + flash + shake") tek dosya olarak dışa aktarabilsin, başka bir kullanıcı/bilgisayar onu içe aktarıp aynı sonucu alsın.
Dosya kendi kendine yeter: paketin kullandığı presetler VE kullanıcı efektlerinin .sksl kodu içine gömülür. LLM'ler de aynı dosyayı yazabilmeli (K-016).

### Biçim (docs\PAKET_BICIMI.md'ye tek tanım olarak yaz; örnek dosya + alan tablosu + hata listesi)
{ "schemaVersion": 1, "kind": "vfxpack", "exportedAtUtc": "...", "app": "Video Efekt Editörü",
  "pack": { "name": "...", "description": "..." },
  "items": [ { "offsetMs": 0, "sortOrder": 0, "intensity": 1, "mix": 1, "seed": 48211,
               "preset": { "name": "...", "effect": "shake" | "user/<code>", "durationMs": 400, "values": { …PresetValues normalleştirilmiş JSON… } } } ],
  "effects": [ { "code": "user/<code>", "name": "...", "sksl": "…tüm dosya…" } ] }
- Zaman tamsayı ms, birim sonekli; kimlik (Id) YOK — DB kimlikleri dosyaya girmez. Yerleşik efektler gömülmez (code ile).

### BLL (MyProject.BLL\PackExchangeService.cs yeni; gerekirse DAL'a yeni metot — DAL ve BLL senin)
- DataResult<string> ExportPack(int packId): yalnız kendi paketi (CurrentSession.UserId; sahiplik serviste). Audit PACK_EXPORTED.
- DataResult<PackImportReport> ImportPack(string json): önce HEPSİNİ doğrula, sonra TEK transaction'da yaz (DbConnectionFactory transaction desteği; yarım içe aktarma
  olmaz). Doğrulama: schemaVersion/kind; her gömülü efekt EffectDescriptor.Parse + EffectCompiler.Compile (K-027); her preset PresetValues.TryParse;
  efekt başvurusu yerleşik ya da dosyada gömülü ya da kullanıcının mevcut efekti olmalı. Çakışmalar:
  * kullanıcı efekti aynı code + aynı sksl (satır sonu normalleştirilmiş) → mevcut olanı kullan; aynı code farklı sksl → `<code>_2` (boşsa _3…) olarak ekle ve o
    paketin presetlerinde başvuruyu yeniden yaz;
  * preset adı çakışırsa "Ad (2)"; paket adı çakışırsa "Ad (içe aktarıldı)", o da varsa "(2)".
  PackImportReport: yeni paket Id, eklenen/yeniden kullanılan efektler, yeniden adlandırmalar (eski → yeni), uyarılar. Audit PACK_IMPORTED.
- Hatalar makinece okunur ve Türkçe: alan yolu ("items[2].preset.values.amplitude") + ne yanlış + geçerli aralık + "bunu mu demek istediniz" (benzer efekt kodu).
  Dosya boyutu sınırı 2 MB; daha büyükse açık hata.
- SQL yalnız SqlParameter; string birleştirme yok.

### UI (MyProject.UI\Packs\ senin)
- PackManagerForm'a "Dışa aktar…" (seçili paket; SaveFileDialog, varsayılan ad "<paket adı>.pkt.json") ve "İçe aktar…" (OpenFileDialog) düğmeleri — kit RoundButton,
  Secondary/Ghost (ekranda tek Primary kuralı). .pkt.json'u forma sürükle-bırak = içe aktar.
- İçe aktarma bitince rapor (yeniden adlandırmalar dahil) kısa bir kit penceresinde ya da durum satırında; liste yenilenir ve yeni paket seçilir.
- Formda iş mantığı yok: yalnız servis çağrısı ve sonucu gösterme.

### Testler
- LibrarySandbox (sahibisin): gidiş-dönüş — paket (yerleşik + 1 kullanıcı efektli preset) dışa aktar → aynı kullanıcıda içe aktar → GetPackPlacementJson
  iki pakette Id'ler hariç aynı; başka kullanıcıda (sandbox test kullanıcısı) içe aktar → kullanıcı efekti onda oluştu; aynı code farklı sksl → _2 ve başvuru yeniden
  yazıldı; bozuk dosyalar (yanlış kind, eksik alan, derlenmeyen sksl, aralık dışı değer, bilinmeyen efekt) → yazım YOK (tablo sayıları değişmedi) ve hata yolu doğru;
  başkasının paketini dışa aktarma reddedildi. Test verisini sonunda temizle (mevcut LibrarySandbox kalıbıyla).
- PackUiSandbox (sahibisin): düğmeler var, seçim yokken Dışa aktar devre dışı; iki temada screen_*.png.

## Hedef değerler
- 10 öğeli paket dışa aktarma ≤ 200 ms, içe aktarma ≤ 1 sn (derleme dahil).

## Bitti sayılır
- [ ] check.ps1 çıkış 0 (paralel sahte KALDI'ları ayır)
- [ ] docs\PAKET_BICIMI.md: bir LLM yalnız bu belgeyle geçerli paket yazabilir (örnek dosya içe aktarılıyor — testte belgedeki örneği kullan)
- [ ] Yarım içe aktarma imkânsız (doğrulama hatasında ve yazım sırasında istisnada transaction geri alınıyor — testte istisna enjekte et)
- [ ] Hocanın formlarına dokunulmadı; uygulama açılıyor

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, "Bitti sayılır" ✅/❌, check.ps1 özeti, `git status --short`, sorunlar, tahminler,
BM'den istekler, öğrenciye 3–6 cümle "Ne öğrendik?" (neden kimlik değil code, neden önce doğrula sonra tek transaction).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Transaction gerçekten tek mi (efekt + preset + paket + öğeler)? Sahiplik ExportPack'te serviste mi?
- Belgedeki örnek dosya testte içe aktarılıyor mu?
- Test verisi temizleniyor mu (DB'de kalıntı)?

---

## WORKER RAPORU

### Değişen / eklenen dosyalar (yalnız G27 sahipliği)
- **Yeni** `MyProject.BLL\PackExchangeService.cs`: `ExportPack(int)`, `ExportPackToFile`, `ImportPack(string)`, `ImportPackFromFile` (2 MB kontrolü okumadan önce),
  `SuggestedFileName`; `PackImportReport` (PackId, PackName, ItemCount, Added/ReusedEffects, Added/ReusedPresets, Renames, Warnings, Errors),
  `PackImportIssue {Path, Message}`, `PackImportRename {Kind, From, To}`. Test kancası `BeforeWrite` (transaction içinde her yazımdan önce "effect/preset/pack/item").
- `MyProject.DAL\EffectPresetRepository.cs`: `GetByName(userId, name)` eklendi (parametreli SQL).
- **Yeni** `MyProject.UI\Packs\PackImportReportForm.cs` (kit CardPanel + tek Primary "Tamam").
- `MyProject.UI\Packs\PackManagerForm.cs`: "Paketlerim" kart başlığında "Dışa aktar…" (Secondary, seçim yoksa devre dışı) ve "İçe aktar…" (Ghost);
  sürükle-bırak (.json/.pkt.json) = içe aktar; başarıda liste yenilenir + yeni paket seçilir + rapor penceresi + durum satırı; hatada durum satırı + kutu.
  Diyaloglar `ChooseExportPath/ChooseImportPath/ShowImportReport/ShowImportError` ile değiştirilebilir (test).
- **Yeni** `docs\PAKET_BICIMI.md`: örnek dosya (yerleşik shake/flash + gömülü `user/karartma`), alan tabloları, çakışma kuralları, hata tablosu, LLM tarifi.
- `tools\LibrarySandbox\Program.cs` (+ csproj: belge gömülü kaynak) — bölüm 13 (38 kontrol); `tools\PackUiSandbox\Program.cs` — bölüm 14 (6 kontrol).

### Tasarım kararları (prompt dışı ya da yorum gerektiren)
- **Preset yeniden kullanımı:** aynı adlı preset kullanıcıda varsa ve efekti + normalleştirilmiş değerleri birebir aynıysa yeniden kullanılır, değilse "Ad (2)".
  Bu olmadan aynı kullanıcıya gidiş-dönüşte etiketler "(2)" alır ve "GetPackPlacementJson Id'ler hariç aynı" sağlanamazdı.
- **Sıkı değer kontrolü:** PresetValues aralık dışını sıkıştırıp uyarı veriyor; içe aktarmada aralık dışı, bilinmeyen parametre ve geçersiz renk **hata**
  (dosya aynı sonucu vermezdi). Hata yolu gerçek JSON yolu: `items[0].preset.values.params.amplitude` (promptta örnek `…values.amplitude` idi).
- `durationMs` bilgi alanı (zarf toplamı); uyuşmazsa uyarı. `seed` yok/0 → rastgele atanır (uyarı), SavePack ile aynı davranış.
- Efekt `_2` yeniden adlandırmasında üst bilgideki `"code"` da `_2` yapılır (yoksa efekt editörde kaydedilince "code" çakışırdı); `_2` doluysa ve birebir
  aynıysa o kullanılır (aynı dosyayı iki kez içe aktarmak `_3` üretmez).
- Aynı preset dosyada birden çok öğede geçiyorsa tek preset oluşur. Paket adı çakışması: "Ad (içe aktarıldı)", sonra "Ad (içe aktarıldı) (2)"…
- Entities'e dokunulmadı (sahiplikte yok): rapor tipleri BLL'de.

### Bitti sayılır
- [❌] check.ps1 çıkış 0 — **3 kez çalıştırıldı, üçü de DERLEME aşamasında başka worker'ların kilidiyle düştü** (benim kodumda hata yok):
  1. `MyProject.UI.exe` kilitli: "EditorUiSandbox (27636)".
  2–3. `MyProject.Effects.dll` kilitli: "EffectsSandbox (36888), EffectsSandbox (21372)" — 19:35/19:36'da başlamış, 20+ dk yoğun CPU, başka worker'ın; kapatmadım.
  Kendi sandbox'larım son değişikliklerden sonra tek başına: **LibrarySandbox TÜM KONTROLLER GEÇTİ (107)**, **PackUiSandbox TÜM KONTROLLER GEÇTİ (25)**.
  `dotnet build` MyProject.BLL / MyProject.UI / iki sandbox projesi: başarılı. BM: boş makinede check.ps1'i yeniden çalıştırın.
- [✅] docs\PAKET_BICIMI.md: LibrarySandbox belgeyi gömülü kaynaktan okuyup ilk ```json bloğunu içe aktarıyor (13w/13x).
- [✅] Yarım içe aktarma imkânsız: doğrulama hatalarında yazım hiç başlamıyor (11 bozuk dosya; tablo sayıları değişmedi, 13u); yazım sırasında 2. öğede
  enjekte istisna → geri alındı, sayılar aynı, B'de yarım efekt yok (13l–13n).
- [✅/⚠] Hocanın formlarına dokunulmadı. UI projesi derleniyor; uygulamayı elle açıp denemedim (UserMainForm PackUiSandbox'ta açılıp çiziliyor, 13. kontrol).

### Hedef değerler
- 10 öğeli paket: dışa aktarma **6 ms** (≤ 200), içe aktarma (derleme + yeni efekt dahil) **26 ms** (≤ 1000). Kapı yalnız `VFX_PERF_STRICT=1`.

### git status --short (yalnız benimkiler)
```
 M MyProject.DAL/EffectPresetRepository.cs
 M MyProject.UI/Packs/PackManagerForm.cs
 M tools/LibrarySandbox/LibrarySandbox.csproj
 M tools/LibrarySandbox/Program.cs
 M tools/PackUiSandbox/Program.cs
?? MyProject.BLL/PackExchangeService.cs
?? MyProject.UI/Packs/PackImportReportForm.cs
?? docs/PAKET_BICIMI.md
```

### Sorunlar / tahminler
- Sürükle-bırak otomatik testte yok (OLE sürükleme taklidi zahmetli); yolu `ImportFile` ile aynı, o test ediliyor.
- Doğrulama okumaları transaction dışında; aynı anda iki içe aktarma aynı adı seçerse ikincisi SQL'de ad benzersizliği varsa hata verip geri alınır (yarım kalmaz).
- Gömülü efekt derlenemezse onu kullanan öğe için ek "bulunamadı" hatası da çıkabilir (gürültü, yanlış değil).

### BM'den istekler
- check.ps1'i paralel worker'lar bitince yeniden çalıştırın (36888/21372 EffectsSandbox süreçleri asılı olabilir).
- G31 (MCP) paket dosyası üretecekse `docs\PAKET_BICIMI.md` + `PackExchangeService.ImportPack` kullanılabilir.

### Öğrenciye: Ne öğrendik?
Veritabanı kimlikleri (Id) yalnız o veritabanında anlamlıdır: senin bilgisayarındaki 17 numaralı efekt başkasında başka bir şeydir ya da hiç yoktur.
Bu yüzden dosyada efektlere `code` ile ("shake", "user/dalga") başvurduk; code anlamı taşır, Id taşımaz. Kullanıcı efektinin kodunu da dosyaya gömdük ki
dosya tek başına yetsin. İçe aktarmada önce her şeyi doğruladık (efektleri gerçekten derledik), sonra hepsini tek transaction'da yazdık: ya tamamı yazılır ya
hiçbiri — 3. öğede hata çıkınca 2 öğesi olan yarım bir paket kalmaz. Bunu bir testte yazımın ortasında bilerek hata fırlatıp tablo sayılarının değişmediğini
görerek kanıtladık.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay. BM strict check.ps1 (tek başına, 2026-10-24): çıkış 0, 13 sandbox, ~5,5 dk. Kod: sahiplik ExportPack'te serviste, tek transaction + enjekte istisnayla geri alma testi, belge örneği testte içe aktarılıyor. Karar kabul: aralık dışı değer içe aktarmada hata (sıkıştırma değil).
