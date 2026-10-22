# G03 · Efekt kütüphanesi: DAL + BLL (efektler, presetler, paketler) + yerleşik efekt senkronu

| Alan | Değer |
|---|---|
| Dalga | 2 |
| Bağımlılık | G02 ✅, G05 ✅ |
| Boyut | orta–büyük |
| Durum | 📝 prompt hazır |

> **Öğrenciye:** `PROMPT` bölümündeki ``` içini yeni bir sohbette Sonnet'e yapıştır. Bitince bana "G03 bitti" de.
> G06 ve G17 ile aynı anda yürütülebilir. Hocanın istediği CRUD'un çekirdeği bu görev.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku (katmanlar, SQL kuralları, tuzaklar, check.ps1). Bu promptla çelişirse bu prompt geçerlidir.
- Mevcut kalıbı taklit et — önce oku: MyProject.DAL\DbConnectionFactory.cs, RoleRepository.cs, UserRepository.cs, AuditLogRepository.cs;
  MyProject.BLL\UserService.cs (doğrulama sırası, DataResult, transaction + audit), AuditService.cs, AuthorizationService.cs;
  MyProject.Helpers\CurrentSession.cs; MyProject.Entities\Result.cs ve G02'nin entity'leri (EffectDefinition, EffectPreset, Pack, PackItem);
  Database\CreateEffectTables.sql (tablolar zaten veritabanında var).
- Efekt kodu ve preset değerleri için hazır kütüphane (oku, DEĞİŞTİRME): C:\Proje\MyProject.Effects —
  BuiltInEffects.LoadAll(), EffectDescriptor.Parse(sksl) → DescriptorResult, Descriptor.ToJson(), EffectCompiler.Compile(sksl) → CompileResult
  (Errors: "Satır N: ..."; Effect'i using ile dispose et), PresetValues.TryParse(json, descriptor) → PresetParseResult, values.ToJson(), values.Warnings.
  Efekt dosya biçimi: C:\Proje\docs\EFEKT_YAZMA.md.
- Aynı anda başka worker'lar çalışıyor olabilir (G06: yeni MyProject.Engine, G17: MyProject.Video). Onların dosyalarına dokunma.

## Görev
Efekt kütüphanesinin veri erişimi (DAL) ve iş kuralları (BLL): yerleşik efektlerin veritabanına senkronu, kullanıcı efektleri,
presetler ve paketler için CRUD; sahiplik ve doğrulama; audit. Arayüz bu görevde YOK (yalnız Program.Main'e tek satır senkron çağrısı).
Ayrıca paketi, editör çekirdeğinin (ayrı görevde yazılıyor) "placePack" komutunun anlayacağı JSON'a çeviren köprü metodu.

## Bağımlılık değişiklikleri
- MyProject.BLL.csproj → ProjectReference ..\MyProject.Effects\MyProject.Effects.csproj (BLL artık efekt kodunu doğrulayabilir).
  BLL'ye Newtonsoft.Json 13.0.3 PackageReference (placement JSON için).
- MyProject.UI.csproj → <PlatformTarget>x64</PlatformTarget> (SkiaSharp yerel kütüphanesi; K-015). Başka değişiklik yok.
- MyProject.UI\Program.cs → Application.Run'dan önce: new EffectLibraryService().SyncBuiltIns(); başarısızsa MessageHelper.Error
  ile mesaj göster ve DEVAM ET (giriş ekranı yine açılsın).

## DAL (MyProject.DAL) — yalnız DbConnectionFactory + SqlParameter; string birleştirerek SQL YASAK
- EffectDefinitionRepository: GetBuiltIns(), GetByCode(int? userId, string code), GetById(int id), GetVisibleTo(int userId)
  (yerleşikler + kullanıcının kendileri), Insert(..., trans), Update(..., trans), Delete(id, trans), GetPresetNamesUsing(effectId).
- EffectPresetRepository: GetByUser(int userId, string search) (JOIN ile EffectName, EffectCode doldur), GetById(int id),
  NameExists(userId, name, excludeId), Insert/Update/Delete(.., trans), GetPackNamesUsing(presetId), GetIdsByEffect(effectId).
- PackRepository: GetByUser(userId, search) (ItemCount ile), GetById(id), GetItems(packId) (SortOrder sıralı; JOIN PresetName, EffectName),
  NameExists, Insert/Update/Delete(.., trans), DeleteItems(packId, trans), InsertItem(item, trans), DeleteItemsByPreset(presetId, trans).
- ARAMA: LIKE için kullanıcı metnindeki %, _, [ karakterlerini kaçır ("[%]", "[_]", "[[]") ve parametreyle ver: "100%" literal aranır.

## BLL (MyProject.BLL) — sınıf ve metot adları BAĞLAYICI
Genel kurallar: dönüş DataResult<T>/Result; mesajlar Türkçe ve ne yapılacağını söyler; SyncBuiltIns hariç her metot
AuthorizationService.EnsureAuthenticated(); sahiplik HEM serviste kontrol edilir HEM SQL'de WHERE UserId=@UserId (savunma derinliği);
başkasının kaydı için "Kayıt bulunamadı ya da erişim izniniz yok." (varlığını sızdırma). Audit EventType ≤ 50, açıklama ≤ 500 karakter (kes).

### EffectLibraryService
- DataResult<int> SyncBuiltIns(): BuiltInEffects.LoadAll() her efekt için (UserId NULL, Code) ile upsert: Name/Category/Description
  üst bilgiden, SkslCode = dosyanın tamamı, DescriptorJson = Descriptor.ToJson(), IsBuiltIn 1; yalnız DEĞİŞEN satırlar güncellenir
  (UpdatedAt = SYSDATETIME()). Dosyadan kaldırılmış yerleşik efektin satırı SİLİNMEZ (presetler bağlı olabilir). Data = eklenen+güncellenen
  sayısı. Tek transaction. Audit BUILTIN_EFFECTS_SYNCED (userId null) yalnız değişiklik varsa.
- List<EffectDefinition> GetEffects(): yerleşikler + oturumdaki kullanıcının efektleri (Category, Name sıralı).
- DataResult<EffectDefinition> GetEffect(int id)
- DataResult<EffectDefinition> SaveUserEffect(int? id, string sksl): EffectDescriptor.Parse hatalarını ve EffectCompiler.Compile hatalarını
  ("Satır N: ...") mesajda satır satır döndür. Code üst bilgiden; aynı kullanıcıda aynı Code varsa (kendisi hariç) hata.
  Name/Category/Description üst bilgiden; DescriptorJson = ToJson(). Insert ya da (yalnız kendi efektini) Update. Yerleşik efekt GÜNCELLENEMEZ.
  Audit EFFECT_CREATED / EFFECT_UPDATED.
- DataResult<List<string>> GetEffectUsage(int id): bu efekti kullanan preset adları.
- Result DeleteUserEffect(int id, bool deleteDependents): kullanılıyorsa ve deleteDependents false → hata, mesajda preset adları ve o
  presetlerin bulunduğu paket adları. true → TEK transaction: o presetlerin paket öğeleri → presetler → efekt. Audit EFFECT_DELETED.
  Yerleşik efekt silinemez.

### EffectPresetService
- List<EffectPreset> GetPresets(string search = null)
- DataResult<EffectPreset> GetPreset(int id)
- DataResult<EffectPreset> SavePreset(EffectPreset preset): ad boş değil, ≤ 100, kullanıcıda benzersiz (dostça mesaj); efekt erişilebilir
  (yerleşik ya da kendi); ParamValuesJson → EffectDescriptor.Parse(effect.SkslCode) + PresetValues.TryParse: hata → Fail; başarılıysa
  veritabanına NORMALLEŞTİRİLMİŞ hâl yazılır (values.ToJson(): schemaVersion, sıkıştırılmış değerler, tam zarf); values.Warnings mesaja eklenir.
  Insert/Update (yalnız kendi). Audit EFFECT_PRESET_CREATED / EFFECT_PRESET_UPDATED.
- DataResult<List<string>> GetPresetUsage(int id): paket adları.
- Result DeletePreset(int id, bool removeFromPacks): kullanılıyorsa ve false → hata (paket adlarıyla); true → tek transaction
  (önce paket öğeleri, sonra preset). Audit EFFECT_PRESET_DELETED.

### PackService
- List<Pack> GetPacks(string search = null)  (ItemCount dolu)
- DataResult<Pack> GetPack(int id)  (Items dolu, SortOrder sıralı)
- DataResult<Pack> SavePack(Pack pack, List<PackItem> items): ad kuralları presetteki gibi; en az 1 öğe; her öğenin preset'i kullanıcının;
  OffsetMs 0..600000, Intensity 0..4, Mix 0..1 (aralık dışı → hangi öğe/alan olduğunu söyleyen hata, sıkıştırma YOK);
  Seed 0 ise 1..16777215 aralığında rastgele atanır (System.Random serbest: render yolu değil; değer kaydedilir → hep aynı desen);
  SortOrder = listedeki sıra. TEK transaction: paket insert/update → eski öğeleri sil → yenilerini ekle. Audit PACK_CREATED / PACK_UPDATED.
- Result DeletePack(int id)  (öğeler CASCADE ile gider). Audit PACK_DELETED.
- DataResult<string> GetPackPlacementJson(int id): editör çekirdeğinin "placePack" komutuna verilecek argümanlar (atMs HARİÇ). BİÇİM BAĞLAYICI:
  {"sourcePackId":7,"items":[{"effect":"shake","offsetMs":0,"params":{"amplitude":20,"frequency":14},
     "envelope":{"attackMs":40,"holdMs":0,"decayMs":300,"curve":"exp"},"intensity":1.0,"mix":1.0,"seed":48211,"label":"Sert Shake"}, ...]}
  - effect: yerleşikse Code; kullanıcı efektiyse "user/" + Code.  params ve envelope presetin ParamValuesJson'undan.
  - label: preset adı. Sıra: SortOrder. Sayılar InvariantCulture. Newtonsoft ile üret (elle string birleştirme yok).

## Oluşturulacak proje: C:\Proje\tools\LibrarySandbox\LibrarySandbox.csproj
- net48 konsol, PlatformTarget x64, LangVersion 7.3; ProjectReference: BLL, DAL, Entities, Helpers. (Bağlantı: DbConnectionFactory'nin
  varsayılan localhost bağlantısı yeterli.) dotnet sln MyProject.sln add ve MyProject.slnx add; eklemeden ÖNCE ve SONRA
  `dotnet sln MyProject.sln list` — başka görevlerin projeleri listede kalmalı (yalnız ekle, hiçbir şeyi silme).
- Argümansız çalışır; SQL Server'a bağlanamazsa anlaşılır mesaj + çıkış 1. Her kontrol GEÇTİ/KALDI, sonda "TÜM KONTROLLER GEÇTİ", çıkış 0/1.
- Hazırlık: iki test kullanıcısı "library.sandbox.a@example.com" ve "library.sandbox.b@example.com" yoksa DOĞRUDAN SQL ile ekle
  (rol User, IsActive = 0 → bu hesaplarla giriş yapılamaz, PasswordHash/Salt rastgele, MustChangePassword 1). CurrentSession.Start ile
  oturumu değiştir. BAŞTA ve SONDA bu iki kullanıcının paketlerini, presetlerini, efektlerini sil (sıra: PackItems → Packs → Presets → Effects).
  Kullanıcıları SİLME (AuditLogs onlara bağlı kalır). Başka hiçbir kullanıcının verisine dokunma.
  1. SyncBuiltIns: shake, flash, rgbsplit DB'de, IsBuiltIn 1, DescriptorJson dolu; ikinci çağrı Data = 0; bir yerleşiğin SkslCode'unu
     SQL ile boz → SyncBuiltIns geri düzeltir (Data = 1).
  2. SaveUserEffect (A): geçerli bir efekt dosyası (code "dalga", 1 float parametre) → oluştu; üst bilgisiz metin → hata mesajında "üst bilgi";
     derleme hatalı metin → mesajda "Satır"; aynı code ikinci kez → hata; yerleşik shake'i güncellemeye çalış → hata.
  3. GetEffects: A → 3 yerleşik + dalga; B → yalnız 3 yerleşik.
  4. SavePreset (A): shake "Sert Shake" {"params":{"amplitude":40}} → DB'de normalleştirilmiş JSON (schemaVersion 1, frequency 14, tam zarf);
     amplitude 120 → kaydedildi, 80'e sıkıştırıldı, mesajda uyarı; {"params":{"amplitud":20}} → mesajda "amplitude" önerisi; aynı ad → hata;
     dalga'dan "Su" preseti → oldu. B: A'nın presetini GetPreset → "bulunamadı ya da erişim"; B, A'nın dalga efektiyle preset → hata.
  5. SavePack (A) "Darbe": Sert Shake@0, flash preseti@0 (önce oluştur), Sert Shake@250, Su@100; Seed 0 olanlara 1..16777215 atandı;
     Intensity 5 → hata (öğe sırası mesajda); GetPack → 4 öğe SortOrder sıralı, PresetName/EffectName dolu.
  6. GetPackPlacementJson: geçerli JSON, 4 öğe, effect sırasıyla "shake","flash","shake","user/dalga", offsetMs 0/0/250/100,
     params ve envelope dolu, label preset adları. JSON'u konsola bas.
  7. DeletePreset("Sert Shake", false) → hata, mesajda "Darbe"; true → silindi ve Darbe 2 öğeye düştü (transaction).
  8. DeleteUserEffect(dalga, false) → hata (Su preseti + Darbe paketi adı); true → efekt, Su preseti ve onun paket öğesi gitti.
  9. Audit: bu çalıştırmada A için EFFECT_CREATED, EFFECT_PRESET_CREATED, PACK_CREATED, EFFECT_PRESET_DELETED kayıtları var.
  10. SQL enjeksiyon denemesi: GetPresets("'; DROP TABLE Packs;--") → boş liste; Packs tablosu hâlâ var.
  11. LIKE kaçışı: "100%_test" adlı preset → GetPresets("100%") onu bulur, GetPresets("100x") bulmaz.

## DOKUNMA
- Hocanın güvenlik/oturum kodu (PasswordHasher, PasswordPolicyValidator, AuthService, CurrentSession — yalnız Start çağrılır), mevcut repository/servisler
- MyProject.Effects, MyProject.Video, MyProject.Engine, Database\*.sql (şema DEĞİŞMEZ), docs, CLAUDE.md, check.ps1
- UI'da yalnız Program.cs ve MyProject.UI.csproj (PlatformTarget) değişir
- C:\Proje\_PLANLAMA içinde yalnızca bu dosyanın (GOREVLER\G03_efekt_kutuphanesi_bll.md) "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Bitti sayılır
- [ ] powershell -NoProfile -ExecutionPolicy Bypass -File C:\Proje\check.ps1 → derleme 0 hata, LibrarySandbox GEÇTİ, çıkış 0
- [ ] LibrarySandbox 1–11 "TÜM KONTROLLER GEÇTİ"; ikinci kez çalıştırınca da geçiyor (temizlik doğru)
- [ ] Yeni SQL'lerin tamamı parametreli (grep ile "+ \"" ve "$\"" içeren SQL satırı olmadığını kontrol et, raporla)
- [ ] Uygulama açılışında SyncBuiltIns çalışıyor (UI'yı başlatamıyorsan kodu göster, raporda belirt)
- [ ] `dotnet sln list` başka görevlerin projelerini de gösteriyor

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen/eklenen dosyalar, "Bitti sayılır" ✅/❌, LibrarySandbox çıktısının
tamamı (6. adımdaki JSON dahil), derleme özeti, `git status --short`, sorunlar/tahminler, ve öğrenciye 4–6 cümle "Ne öğrendik?"
(repository/servis ayrımı, sahiplik neden hem serviste hem SQL'de, transaction neden, LIKE kaçışı ve SQL enjeksiyonu, normalleştirilmiş JSON neden).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Yeni bağımlılık oku: BLL → Effects (K-027). Effects DB bilmiyor; yön temiz.
- İncele: string birleştirmeli SQL var mı; sahiplik WHERE'de de var mı; transaction'lar; Seed aralığı; placement JSON biçimi G06 `placePack` ile uyumlu mu
  (G06 incelemesinden sonra uçtan uca deneyeceğim: GetPackPlacementJson → atMs eklenip Execute).
- Hocaya gösterim: preset/paket CRUD ekranları (G08/G09) bu servislerin üstüne yazılacak.

---

## WORKER RAPORU
**Eklenen:** `MyProject.DAL\{SqlLike,EffectDefinitionRepository,EffectPresetRepository,PackRepository}.cs`;
`MyProject.BLL\{LibraryHelper,EffectLibraryService,EffectPresetService,PackService}.cs`; `tools\LibrarySandbox\{LibrarySandbox.csproj,Program.cs}`.
**Değişen:** `MyProject.BLL.csproj` (Effects ProjectReference + Newtonsoft.Json 13.0.3), `MyProject.UI.csproj` (PlatformTarget x64),
`MyProject.UI\Program.cs` (açılışta SyncBuiltIns; hata → MessageHelper.Error, devam), `MyProject.sln` + `MyProject.slnx` (LibrarySandbox eklendi).

**Bitti sayılır**
- ❌/✅ check.ps1: derleme 0 hata, LibrarySandbox GEÇTİ, VideoSandbox + EffectsSandbox GEÇTİ. **Çıkış kodu 1**: tek kalan `EngineSandbox` (G06'nın yarım
  sandbox'ı: `EngineSandbox.exe` henüz derlenmemiş, "dosyayı bulamıyor"). Benim işimden kaynaklanmıyor; G06 bitince yeniden çalıştırılmalı.
- ✅ LibrarySandbox 1–11 (+ek kontroller) "TÜM KONTROLLER GEÇTİ (69)"; ikinci çalıştırmada da geçti, test kullanıcılarında artık efekt kalmadı.
- ✅ SQL parametreli: DAL'da `+ "` içeren satırlar yalnız sabit `SelectColumns` + sabit WHERE metni birleştirir (kullanıcı verisi hiç birleşmiyor);
  `$"` içeren SQL satırı yok. LIKE metni `@Search` parametresiyle, `SqlLike.Contains` ile kaçırılarak gider.
- ✅ Açılışta SyncBuiltIns: `Program.cs` içinde `Application.Run`'dan önce (UI'yı çalıştırmadım, yalnız kod).
- ✅ `dotnet sln MyProject.sln list`: eklemeden önce 9, sonra 10 proje (G06'nın Engine/EngineSandbox'ı ben bakarken henüz çözümde yoktu; sonradan 12 satır = 10 proje + başlık); hiçbiri silinmedi.

**LibrarySandbox çıktısı (özet; 6. adımdaki JSON dahil, `Formatting.None` üretilir, burada okunur olsun diye girintili basıldı)**
Tüm adımlar GEÇTİ (1a–1e, 2a–2g, 3a–3b, 4a–4k, 5a–5h, 6a–6i, 7a–7d, 8a–8g, 9 ×5, 10a–10c, 11a–11e, 12). 6. adım JSON'u (Seed'ler rastgele atanır):
```
{"sourcePackId":2,"items":[
 {"effect":"shake","offsetMs":0,"params":{"amplitude":40.0,"frequency":14.0},"envelope":{"attackMs":40,"holdMs":0,"decayMs":300,"curve":"exp"},"intensity":1.0,"mix":1.0,"seed":10770799,"label":"Sert Shake"},
 {"effect":"flash","offsetMs":0,"params":{"strength":0.85,"color":"#FFF2C0"},"envelope":{"attackMs":33,"holdMs":0,"decayMs":250,"curve":"exp"},"intensity":1.0,"mix":1.0,"seed":12906818,"label":"Flaş beyaz"},
 {"effect":"shake","offsetMs":250,"params":{"amplitude":40.0,"frequency":14.0},"envelope":{"attackMs":40,"holdMs":0,"decayMs":300,"curve":"exp"},"intensity":0.5,"mix":0.8,"seed":13511649,"label":"Sert Shake"},
 {"effect":"user/dalga","offsetMs":100,"params":{"genlik":0.8},"envelope":{"attackMs":50,"holdMs":0,"decayMs":400,"curve":"smooth"},"intensity":1.0,"mix":1.0,"seed":777,"label":"Su"}]}
```
**Derleme:** `dotnet build MyProject.sln` 0 uyarı / 0 hata (G06 dosyaları henüz çözümde değilken ve sonrasında).
**git status --short** (benim dosyalarım): M BLL.csproj, UI.csproj, UI/Program.cs, sln, slnx; ?? 4 DAL + 4 BLL dosyası, tools/LibrarySandbox/. (Diğerleri G06/G17'nin.)

**Sapmalar / kararlar (tahmin işaretli)**
- DAL imzalarına sahiplik için `userId` ekledim: `Delete(id, userId, trans)`, `DeleteItems(packId, userId, trans)`, `DeleteItemsByPreset(presetId, userId, trans)`,
  `GetPresetNamesUsing(effectId, userId)`, `GetIdsByEffect(effectId, userId)` (savunma derinliği; başkasının preset adları sızmaz). BLL imzaları promptla birebir.
- `EffectDefinitionRepository.Update` Code'u da günceller (prompt "Code üst bilgiden" diyor); yerleşik senkronu aynı Update'i `UserId = null` ile kullanır.
- Yerleşik efekti güncelleme/silme girişimi "Yerleşik efektler …" mesajı verir (yerleşik herkese görünür, varlık sızmaz); başkasının kaydı için "Kayıt bulunamadı ya da erişim izniniz yok.".
- Kullanıcı Seed'i verdiyse 0..16777215 dışı reddedilir (prompt yalnız 0 → rastgele diyordu; **tahmin**).
- `GetEffectUsage`/`GetPresetUsage` yalnız kullanıcının kendi presetlerini listeler (yerleşik efektte başkalarının presetleri sızmasın).
- Program.cs'e prompttaki "tek satır" yerine try/catch'li küçük blok koydum (BLL istisna fırlatırsa giriş ekranı yine açılsın).
- `LibraryHelper` (internal) ortak transaction/audit-kesme/oturum yardımcısı.

**Ne öğrendik?**
Repository yalnız SQL'i bilir (tek tablo, parametreli sorgu), servis ise kuralları ve iş akışını (doğrulama, sahiplik, audit); böylece SQL ve iş mantığı ayrı ayrı değişebilir.
Sahiplik hem serviste hem SQL'de (`WHERE UserId = @UserId`) kontrol edilir: servis dostça hata verir, SQL ise servisteki bir unutkanlık olsa bile başkasının satırına dokunulmasını engeller (savunma derinliği).
Transaction, "paket + öğeleri" ya da "efekt + presetleri + paket öğeleri" gibi çok adımlı yazmaların ya hep ya hiç olmasını sağlar; yarıda hata olursa Rollback ile veri tutarlı kalır
(bu tablolarda NO ACTION FK olduğundan silme sırasını BLL yönetir). LIKE'ta `%`, `_`, `[` özel karakterlerdir: kaçırmazsak "100%" her şeyi eşler; kaçırıp parametreyle gönderirsek hem doğru sonuç
hem SQL enjeksiyonuna karşı koruma elde ederiz (`'; DROP TABLE` sadece düz metin olur). Preset JSON'unu normalleştirip (eksikler varsayılanla, değerler aralığa sıkışmış, tam zarf) kaydetmek,
sonradan efektin varsayılanı değişse bile presetin aynı sesi/görüntüyü vermesini ve her okuyucunun aynı biçimi görmesini sağlar.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- `check.ps1` BM tarafından yeniden çalıştırıldı: çıkış 0, LibrarySandbox 69 GEÇTİ.
- SQL: DAL'da birleştirme yalnız sabit metinler (`SelectColumns` + sabit WHERE); kullanıcı verisi hep `SqlParameter`. Sahiplik SQL WHERE'de de var.
  DAL imzalarına `userId` eklenmesi (savunma derinliği) kabul. Program.cs try/catch'li senkron kabul.
- Uçtan uca köprü (BM): yerleşik + kullanıcı efekti, 3 preset, 4 öğeli paket → `GetPackPlacementJson` → G06 `placePack` Ok (ayrıntı G06 incelemesinde). Test verisi silindi.
- Not: paket öğesinin tohumu DB'de sabit → aynı paket iki kez yerleştirilirse iki yerleşim aynı titrer (K-021'e uygun; ileride "yerleştirirken tohumu yenile" seçeneği düşünülebilir, FIKIRLER).
