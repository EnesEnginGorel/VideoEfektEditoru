# BAŞMÜHENDİS BELGESİ

> Bu belge projenin **tek doğru kaynağıdır**. Bir karar burada yazmıyorsa alınmamıştır.
> Başmühendis (Opus oturumu) her oturuma bu dosyayı okuyarak başlar.
> Son güncelleme: 2026-10-22 (akşam)

---

## 1. Proje tek cümlede

**Matematikle üretilen efektleri (shader) videolara uygulayan, efektleri zamanlamasıyla "preset" ve "paket" olarak
kaydedip tekrar kullandıran, kullanıcı girişli bir WinForms masaüstü video aracı.**

Proje adı (hocaya bildirilen): **Video Efekt Editörü** — "videoya efekt ekleyip kaydedebileceğin, giriş-kayıt sistemli bir C# uygulaması".
Sunumda: "Video editörü yaptım, özellikle efekt kısmına odaklandım." M1'de katman yok; üst üste efekt (zincir) var.

İki amacı var, ikisi de eşit önemde:
1. **Okul ödevi:** CRUD + login/kayıt, çalışan bir uygulama. İlk teslim: 2026-11-04 civarı (2 hafta).
2. **Öğrenme:** Öğrenci VFX / shader / efekt matematiği öğrenmek istiyor. Kod "neden"iyle yazılır; formüllerin
   görsel etkisi açıklanır. Worker'a verilen görevler de bunu gözetir (yorumlar + rapor içinde kısa açıklama).

## 2. Ekip ve roller

| Rol | Kim | Ne yapar | Ne yapmaz |
|---|---|---|---|
| Ürün sahibi / öğrenci | Kullanıcı | Karar verir, test eder, hocaya sunar | — |
| Başmühendis | Opus (bu belgenin sahibi) | Mimari, karar, görev promptu yazma, **worker oturumlarını kendisi başlatır** (K-028), inceleme, belgeleri güncel tutma | **Uygulama kodu yazmaz** (spike/deneme hariç) |
| Worker | Sonnet (başmühendisin açtığı ayrı oturum) | Görev dosyasındaki işi yapar, rapor yazar | Mimari karar vermez, görev dışı dosyaya dokunmaz, `_PLANLAMA/` içinde yalnızca kendi görev dosyasının rapor bölümünü yazar |

## 3. Çalışma modeli (K-028'den itibaren)

```
Başmühendis ──yazar──▶ GOREVLER/Gxx_ad.md (PROMPT bölümü)
Başmühendis ──start_session──▶ ayrı Claude Code oturumu, model Sonnet, effort medium/high, klasör C:\Proje
                               (bağımsız görevler aynı anda; kısa başlatma metni aşağıda)
Sonnet ──kod + derleme + test──▶ C:\Proje\...  ──doldurur──▶ GOREVLER/Gxx_ad.md (WORKER RAPORU)
Oturum bitince bildirim gelir ──▶ Başmühendis raporu + git diff + check.ps1 ile inceler ──▶ ONAY | DÜZELTME (Gxx-b)
Başmühendis ──öğrenciye özetler, onay alınca commit──▶ YOL_HARITASI.md + SESSION_LOG.md günceller
```
**Worker başlatma metni** (start_session brief'i; görev dosyası kendi kendine yeter):
"C:\Proje\_PLANLAMA\GOREVLER\<dosya>.md dosyasını aç. "## PROMPT" başlığı altındaki ``` bloğunun içi senin görevin: onu eksiksiz uygula.
Aynı dosyadaki "BAŞMÜHENDİS NOTLARI" bölümünü okuma; _PLANLAMA altındaki başka hiçbir dosyayı okuma. İş bitince aynı dosyanın en
altındaki "WORKER RAPORU" bölümünü doldur. git commit atma."
- Oturumlar **aynı klasörde** (C:\Proje, worktree yok) çalışır: görevler arası dosya çakışması promptlarda önlenmiştir
  (ör. Dalga 2: yalnız G03 ve G06 çözüme proje ekler, ikisi de "dotnet sln list" kuralına uyar). Yeni dalgada da böyle planla.
- Effort: büyük/kritik görev **high** (ör. G06, G17), CRUD/düz görev **medium** (ör. G03). Öğrenci isterse değiştirir.
  ⚠️ start_session effort'u BM oturumunun effort'uyla sınırlar ve sessizce kırpar (BM medium iken G06–G18, G13, G16 medium çalıştı).
  Başlattıktan hemen sonra `get_session` ile doğrula; düşükse `set_session_effort` (yalnız sonraki turdan geçerli) → ilk turu `stop_session`
  ile durdur ve mesajla yeniden başlat.
- Worker'ın raporuna körü körüne güvenme: hız ölçümleri paralel yükte yanıltır, arayüzü göremez (RISKLER G4, G5).

**Görev promptu kuralları** (başmühendis kendine):
- Prompt **kendi kendine yeter**: worker bu konuşmayı görmez. Gerekli bağlamı, dosya yollarını, kalıbı içerir.
- Bir görev = bir oturumda bitebilecek, tek konulu iş (ideal: 1–3 saat insan işi, ≤ ~10 dosya).
- Her görevde **"Bitti sayılır" ölçütleri** somut ve kontrol edilebilir (derleniyor, şu form açılıyor, şu test geçiyor).
- Worker'a **neyi değiştirmeyeceği** açıkça yazılır (özellikle hocanın güvenlik kodları).
- Worker commit **atmaz**; commit'i başmühendis incelemeden sonra öğrenciyle birlikte atar.
- Öğrenme notu istenir: worker, raporunda yaptığı şeyin "neden"ini 3–6 cümleyle öğrenciye anlatır.

## 4. Mevcut sistem (öğrencinin yazdığı, hocanın istediği tarzda)

- **.NET Framework 4.8**, **WinForms**, SDK tarzı csproj'lar, `MyProject.sln` (+ `.slnx`).
- **SQL Server**, veritabanı `SecureUserManagementDB`, bağlantı `App.config` → `DbConn` (Integrated Security, localhost).
- Katmanlar ve bağımlılık yönü: `Entities ← Helpers ← DAL ← BLL ← UI`
  - **Entities:** düz sınıflar (`User`, `Role`, `Result`/`DataResult<T>` …)
  - **Helpers:** `CurrentSession` (statik oturum), `PasswordHasher` (PBKDF2), `MessageHelper`, `EmailService` …
  - **DAL:** `DbConnectionFactory` (ADO.NET, parametreli sorgu, transaction desteği) + `XxxRepository` sınıfları
  - **BLL:** `XxxService` sınıfları; doğrulama + yetki (`AuthorizationService.EnsureAdmin`) + audit (`AuditService.Log`)
  - **UI:** Formlar; `Program.Main` → `LoginForm` → `AdminMainForm` / `UserMainForm`
- Kodda **"Kılavuz Madde N"** atıfları var → hocanın bir kılavuzu var. **Yeni kod da bu kılavuza uymalı.**
- Dosyalar UTF-8. (PowerShell 5.1 `Get-Content` ile BOM'suz UTF-8'i bozuk gösterir — worker'lar dosya okumak/yazmak
  için editör araçlarını kullanmalı, `Set-Content`/`Out-File` ile kaynak dosya yazmamalı.)

### Yeni kodun uyacağı kalıp (değişmez kural)
- Yeni tablo → `Database/*.sql` script (idempotent: `IF NOT EXISTS`), mevcut `CreateDatabase.sql` stilinde.
- Yeni varlık → `MyProject.Entities` içinde düz sınıf.
- Veri erişimi → `MyProject.DAL/XxxRepository.cs`, **yalnızca** `DbConnectionFactory` + `SqlParameter` ile. String birleştirerek SQL **yasak**.
- İş kuralı → `MyProject.BLL/XxxService.cs`, dönüş tipi `DataResult<T>` / `Result`; **sahiplik kontrolü** (kayıt `CurrentSession.UserId`'ye ait mi) serviste yapılır.
- Önemli olaylar `AuditService.Log(...)` ile loglanır (EFFECT_PRESET_CREATED vb.).
- UI yalnızca BLL'yi çağırır; DAL'a doğrudan erişmez.

## 5. Hedef mimari

```
MyProject.Entities   + EffectDefinition, EffectPreset, Pack, PackItem (+ ileride Project, TimelineEvent)
MyProject.Helpers    (değişmez, gerekirse küçük yardımcılar)
MyProject.DAL        + EffectDefinitionRepository, EffectPresetRepository, PackRepository
MyProject.BLL        + EffectLibraryService, EffectPresetService, PackService
MyProject.Effects    YENİ — SkiaSharp + efekt motoru. Veritabanını BİLMEZ.
MyProject.Video      YENİ — ffmpeg süreçleri (okuma/yazma/ffprobe). Efekt BİLMEZ.
MyProject.Engine     YENİ (K-020) — ProjectDocument + EditorSession (komutlar, geri al) + Renderer (Video+Effects). UI ve DB BİLMEZ.
MyProject.UI         + EditorForm, PresetManagerForm, PackEditorForm, RegisterForm (K-009), ShaderEditorForm
tools/vfxcli         YENİ (K-020, M1) — Engine'in komut satırı yüzü: render, kare PNG, komut listesi, katalog dökümü
docs/EFEKT_YAZMA.md  Efekt dosya biçiminin tek tanımı (K-019, K-022) — insan ve LLM için
Database             + CreateEffectTables.sql
```

Bağımlılık: `UI → BLL → DAL`, `BLL → Effects` (K-027), `UI → Engine → (Effects, Video)`, `vfxcli → Engine`. `Effects` ve `Video` birbirini tanımaz;
`Engine` ikisini birleştirir: `Video kare verir → Effects işler → Video yazar`. Engine efekt tanımlarını bir arayüzden
(`IEffectSource`) alır: yerleşikler gömülü dosyalardan, kullanıcı efektleri BLL'den (UI bağlar). **İş mantığı formda olmaz.**

### 5.1 Efekt modeli (ÇEKİRDEK KARAR — K-005)

**Her efekt = tek bir `.sksl` dosyası** (K-019): başta `/*{ JSON }*/` üst bilgi, uniform satırlarında `// @…` parametre işaretleri,
sonra kod. Biçimin tam tanımı: `docs/EFEKT_YAZMA.md`. Efekt başına ayrı C# sınıfı yazılmaz.
Yerleşik efektler (shake, flash, RGB kayma…) ile kullanıcının kendi yazdığı efektler **aynı formattadır**;
fark sadece `UserId` (yerleşikler için NULL) ve `IsBuiltIn` bayrağıdır.
Fikir kaynağı: ISF (Interactive Shader Format) — shader + JSON başlık → arayüz otomatik oluşur.

Bu sayede:
- Parametre kaydırıcıları şemadan **otomatik** üretilir (her efekt için form tasarlanmaz).
- "Kullanıcı kendi efektini yazıp kaydetsin" özelliği neredeyse bedavaya gelir (Faz 2: metin kutusu + derle + hata göster).
- Dış kütüphanelerden (gl-transitions, ISF, yan proje) efekt almak = metni dönüştürüp tabloya eklemek.

**Motorun her efekte verdiği standart uniform'lar** (isimler sabit, değişmez):

| Uniform | Tip | Anlamı |
|---|---|---|
| `image` | `shader` | Girdi kare (önceki efektin çıktısı) — `image.eval(p)` ile örneklenir |
| `uResolution` | `float2` | Kare boyutu (piksel) |
| `uTime` | `float` | Efektin **yerel** zamanı (sn): efekt başladığında 0 |
| `uDuration` | `float` | Efektin süresi (sn) |
| `uProgress` | `float` | `uTime / uDuration`, 0→1 |
| `uEnv` | `float` | Zarf değeri 0–1, **motor hesaplar** (K-010). Efektin "ne kadar güçlü" olduğu an be an |
| `uIntensity` | `float` | Genel şiddet çarpanı (varsayılan 1). Paket içindeki öğe bunu ölçekleyebilir |
| `uSeed` | `float` | Efekt örneğinin tohumu; rastgelelik yalnız `hash(konum, uFrame, uSeed)` (K-017) |
| `uFrame` | `float` | Küresel kare numarası (gren/glitch her karede değişsin) |
| `uScale` | `float` | `uResolution.y / 1080` — koda gömülü piksel sabitlerini çözünürlükten bağımsız yapmak için (K-018) |

**Parametreler koddan (K-017):** `uniform float amplitude; // @label "Genlik (px)" @unit px @min 0 @max 80 @default 12 @desc "..."`,
renk: `uniform half3 color; // @color @default #FFF2C0`. `@unit px` olan değer "1080p pikseli"dir; motor shader'a vermeden
`uScale` ile çarpar (K-018). Üst bilgi (`code`, ad, kategori, açıklama, zarf, blend) dosya başındaki JSON'da. Her efektin başına
`_prelude.sksl` (hash12, noise2, rotate2, sdCircle, sdRing, sdBox, luma) eklenir; hata satırı prelude satır sayısı kadar geri kaydırılır
(üst bilgi kodda kaldığı için satırlar kullanıcının dosyasıyla birebir — B-003). Motor efekt başına `Mix` (opaklık) uygular.

Zarf (`attackMs`, `holdMs`, `decayMs`, `curve`) uniform **olmaz**; motor onunla `uEnv`'i hesaplar.
Böylece shader'lar "zamanı" düşünmez, sadece `uEnv` ile çarpar: shake `p += A·dalga(t)·uEnv`, flash `mix(c, beyaz, uEnv)`.
`blend`: `normal` (efekt kareyi değiştirir — bozan efektler) | `add` / `screen` (efekt siyah zeminde ışık üretir,
motor kareye toplar — K-011). M1'de hepsi `normal`; add/screen M2'de overlay'lerle gelir.

**Efekt zinciri:** Aynı anda aktif birden çok efekt varsa sırayla uygulanır: kare → efekt1 → ara yüzey → efekt2 → …
(Her efekt bir öncekinin çıktısını `image` olarak alır.) Performans gerekirse ileride birleştirilir; şimdilik basitlik.

### 5.2 Veri modeli (taslak v2 — K-006)

```
EffectDefinitions  EffectDefinitionId PK, UserId NULL FK→Users (NULL = yerleşik), Code NOT NULL, Name, Category,
                   SkslCode NVARCHAR(MAX) (= tüm .sksl dosyası, ASIL KAYNAK), DescriptorJson NULL (SkslCode'dan türetilen
                   önbellek), IsBuiltIn BIT, CreatedAt   + UX (UserId, Code)   (K-019)
EffectPresets      EffectPresetId PK, UserId FK, EffectDefinitionId FK, Name, ParamValuesJson,
                   DurationMs INT, CreatedAt, UpdatedAt
Packs              PackId PK, UserId FK, Name, Description, CreatedAt, UpdatedAt
PackItems          PackItemId PK, PackId FK (CASCADE), EffectPresetId FK, OffsetMs INT, SortOrder INT,
                   Intensity FLOAT DEFAULT 1   -- uIntensity'ye gider (VFX Factory "parlaklık oranı" ile aynı fikir)
                   Mix FLOAT DEFAULT 1, Seed INT DEFAULT 0
(+ EffectDefinitions: IsPublic, SourceUrl, License; EffectPresets ve Packs: IsPublic — paylaşılan galeri M2)
--- Faz 2+
Projects           ProjectId, UserId, Name, VideoPath, CreatedAt
TimelineEvents     TimelineEventId, ProjectId FK, PackId FK, StartMs INT
```

- `PackItems` öğrencinin taslağındaki `PaketEfekt` çoka-çok ara tablosudur; ayrı PK eklendi çünkü **aynı preset
  bir pakette birden fazla kez** yer alabilir ("shake + flash + shake").
- `OffsetMs`: paketin başlangıcına göre gecikme. Paket zaman çizgisinde `StartMs`'e bırakılınca efektin mutlak
  başlangıcı = `StartMs + OffsetMs`, bitişi = `+ DurationMs`.
- Ayar değerleri JSON tutulur (şema efekte göre değiştiği için). Tablolar İngilizce adlı (mevcut `Users`, `Roles` ile tutarlı).
- Silme kuralı: kullanılan bir preset silinirken kullanıcı uyarılır (hangi paketlerde var gösterilir); kararı BLL verir.
- **Kütüphane ≠ proje (K-021):** DB tabloları *kütüphanedir*. Paket zaman çizgisine bırakılınca içeriği `ProjectDocument`'a
  **kopyalanır** (`sourcePackId` ile); proje dosyası kendi kendine yeter, kütüphane sonradan değişse de aynı çıktıyı verir.

### 5.2.1 ProjectDocument (K-020, K-021 — ayrıntılı şema G06'da)

```json
{ "schemaVersion": 1, "fps": 30, "media": { "path": "klip.mp4" },
  "tracks": [ { "id": "trk_1", "kind": "effects", "items": [
      { "id": "fx_1", "effect": "shake", "startMs": 3200, "seed": 48211, "intensity": 1, "mix": 1,
        "params": { "amplitude": 20 }, "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" },
        "sourcePackId": 7 } ] } ],
  "markers": [ { "id": "mk_1", "atMs": 3200, "label": "vuruş" } ] }
```
- Her öğenin kalıcı **metin kimliği** (`fx_1`); komutlar ve LLM'ler öğeye bununla başvurur, liste sırasıyla değil.
- Efekte **`code`** ile başvurulur: yerleşik `"shake"`, kullanıcınınki `"user/<code>"`.
- Dış biçimlerde (JSON, komut, DB) zaman **tamsayı ms** ve alan adında birim (`startMs`, `decayMs`). Motor içi `double` saniye serbest.
- Konum/boyut **0–1** (sol üst 0,0); piksel yalnız `@unit px` parametrelerinde ve 1080p referanslı (K-018).
- Adlar OpenTimelineIO'ya yakın (tracks/items/markers) → ileride OTIO dışa aktarma kolay.
- Parametre değeri ileride `sayı | {"keys":[…]}` olabilir (keyframe); M1 yalnız sayı/renk okur, bilinmeyen biçimde anlaşılır hata.

### 5.3 Video hattı (spike ile doğrulandı — K-004)

- ffmpeg **doğrudan `Process`** ile çağrılır; FFMpegCore kullanılmaz (sihir yok, öğretici, tam kontrol).
- Girdi videosu önce **çalışma kopyasına** normalleştirilir (K-023); aşağıdaki okuma/yazma bu temiz kopya üzerinde çalışır.
- **Okuma:** `ffmpeg [-ss başlangıç] -i girdi [-vf scale=...] -f rawvideo -pix_fmt bgra pipe:1` → stdout'tan kare kare `w*h*4` bayt.
- **Yazma:** `ffmpeg -y -f rawvideo -pix_fmt bgra -s WxH -r FPS -i pipe:0 -c:v libx264 -pix_fmt yuv420p çıktı.mp4`
- **Bilgi:** `ffprobe -v error -select_streams v:0 -show_entries stream=width,height,r_frame_rate,nb_frames:format=duration -of json`
- **Önizleme:** ~480p'ye ölçeklenmiş okuma, ayrı thread, kare kuyruğu; ileri sarmada süreç `-ss` ile yeniden başlatılır.
- **Dışa aktarma:** tam çözünürlük, arka plan thread'i, ilerleme çubuğu, iptal. Ses: Faz 1'de orijinal ses `-map 1:a?` ile
  kaynaktan kopyalanabilir (bonus).
- ⚠️ **net48 tuzağı:** `Process.StandardInput` ilk kullanımda UTF-8 **BOM (3 bayt)** yazar ve ham video akışını bozar.
  Süreç başlatılmadan önce `Console.InputEncoding = new UTF8Encoding(false);` yapılmalı. (Spike'ta bulundu.)
- ffmpeg yolu: önce `PATH`, yoksa ayarlardan. Öğrencinin makinesinde ffmpeg 8.1 (winget) kurulu.

### 5.4 Çizim

- **SkiaSharp 3.116.1** (MIT). Efektler `SKRuntimeEffect.CreateShader` + `SKRuntimeShaderBuilder` ile.
- Önizleme kontrolü: `SkiaSharp.Views.WindowsForms` → `SKControl` (CPU). GPU (`SKGLControl`) yalnızca performans sorunu olursa.
- Ölçülen (spike, 4 efekt birleşik shader, CPU): **854×480 ≈ 10 ms/kare**, **1920×1080 ≈ 100 ms/kare**.
  → Canlı önizleme 480p'de rahat; 1080p dışa aktarma ~10 fps (10 sn klip ≈ 30 sn). Kabul edilebilir.

## 6. Karar günlüğü

| No | Tarih | Karar | Neden |
|---|---|---|---|
| K-001 | 2026-10-21 | UI: **WinForms, .NET Framework 4.8** (mevcut proje) | Mevcut sistem böyle; taşıma riski 2 haftaya değmez |
| K-002 | 2026-10-21 | Veritabanı: **SQL Server**, mevcut `SecureUserManagementDB` | Mevcut sistem |
| K-003 | 2026-10-21 | Efekt çizimi: **SkiaSharp 3.x + SkSL** | Ücretsiz, net48'de çalışıyor (doğrulandı), GLSL'e yakın → öğretici |
| K-004 | 2026-10-21 | Video: **ffmpeg + Process + rawvideo pipe**, FFMpegCore yok | Spike'ta uçtan uca çalıştı; daha şeffaf |
| K-005 | 2026-10-21 | **Efekt = SkSL + JSON parametre şeması**, yerleşik ve kullanıcı efektleri aynı format | Otomatik UI, özel efekt editörü bedava, dış kütüphane aktarımı kolay |
| K-006 | 2026-10-21 | Tablolar İngilizce; `EffectDefinitions` ayrı tablo; `PackItems` kendi PK'sı ile | Tutarlılık; aynı preset pakette tekrar edebilir |
| K-007 | 2026-10-21 | Git: `main`; `KULLANICILAR_VE_SIFRELER.txt`, `SentEmails/`, video dosyaları ignore | Hassas veri depoya girmesin |
| K-008 | 2026-10-21 | Çalışma modeli: Opus başmühendis + Sonnet worker, görevler `GOREVLER/` altında | Öğrencinin isteği; maliyet ve odak |
| K-009 | 2026-10-21 | **İki yoldan hesap:** (1) kullanıcı `RegisterForm` ile kendi hesabını açar → rol `User`, `IsActive=1`, `MustChangePassword=0`, parolayı kendisi seçer (mevcut `PasswordPolicyValidator` uygulanır), audit `USER_REGISTERED`; (2) Admin mevcut `CreateUserForm` ile eklemeye devam eder (geçici parola + ilk girişte değiştirme). Kılavuz Madde 3/7 kısıtı kaldırıldı; ilgili yorumlar güncellenir. Kayıtla Admin rolü **alınamaz**. | Öğrencinin kararı |
| K-010 | 2026-10-21 | **Ortak zarf (envelope) standardı:** zarfı motor C#'ta hesaplar, shader'a `uEnv` (0–1) olarak verir. Her efekt `dalga × uEnv × uIntensity` yapısında. Zarf parametreleri: `attackMs`, `holdMs`, `decayMs`, `curve` (exp / linear / smooth). Varsayılan "hızlı başla, yavaş bit": tepe 0 ms'de değil, **33–67 ms**'de. Ses efektleri (Faz 4) aynı zarfı kullanır. | Tüm efektler tutarlı ve profesyonel hisseder; VFX Factory ile ortak dil |
| K-011 | 2026-10-21 | **Işık overlay'leri siyah zeminde, add/screen karışımıyla** bindirilir; alfa gerekmez. Alfa yalnızca gerçekten opak öğeler (obje, yazı) için (Faz 3). | Alfa yakalama/aktarma kırılgan (VFX Factory tecrübesi); profesyonel overlay paketleri de böyle |
| K-012 | 2026-10-21 | **VFX Factory köprüsü Faz 2–3'te.** Faz 1'de entegrasyon yok (en fazla teslim bonusu: tek bir flaş overlay'i). Projeye yalnızca **öğrencinin kendi ürettiği** kod/doku/öğe girer; VFX Factory'deki dış referans materyaller (Unity paket dokuları, indirilmiş GIF'ler) **asla** girmez. | Kapsam disiplini + telif |
| K-014 | 2026-10-21 | **Yerleşik efektler dosya olarak yaşar:** `MyProject.Effects/BuiltIn/<kod>.sksl` (tek dosya, K-019; gömülü kaynak). BLL açılışta bunları `EffectDefinitions`'a `Code` ile upsert eder (`IsBuiltIn=1`). SQL içinde shader kodu yok. | Shader'ı düzenlemek = dosyayı düzenlemek; git diff okunur; seed SQL'i şişmez |
| K-015 | 2026-10-21 | **Teknik standartlar:** C# **7.3** (net48 varsayılanı; record, switch ifadesi, `using var`, nullable yok). JSON: **Newtonsoft.Json 13.0.3**. Yeni exe'ler `PlatformTarget x64` (Skia yerel kütüphanesi). Deneme/test konsolları `tools/` altında, sln'de. Takvim gün/hafta değil **dalga** (YOL_HARITASI). M1 ~2026-11-04, final Aralık. | Uyumluluk; LLM hızıyla gün planı anlamsız |
| K-016 | 2026-10-22 | **Yapay zekâya uygun taban ("AI-ready"):** (1) Her şey metin/veri: efekt = SkSL + JSON, preset/paket = JSON, proje/zaman çizgisi = tek bir `ProjectDocument` JSON'u (DB bunu saklar; kanonik biçim JSON). (2) **Komut katmanı:** kullanıcının her eylemi adlı bir komut + JSON argüman (`AddEffect`, `SetParam`, `PlacePack`, `Export`…) olarak `EditorSession` üzerinden geçer; form yalnızca komut gönderir ve modeli çizer, iş mantığı formda YOK. Bu, ileride hem geri al/yinele'yi hem de yapay zekâ/CLI erişimini bedava verir. (3) Kendini tanıtan veri: şemada efekt ve parametre `description` alanları; hatalar makinece okunur ve açıklayıcı (satır numaralı derleme hatası). (4) Başsız (UI'sız) çalışabilme: Effects/Video zaten UI bilmiyor; M2'de `tools/vfxcli` (render, önizleme PNG, katalog dökümü). (5) Belirlenimlilik (S-006): yapay zekâ çıktısını PNG/özetle doğrulayabilir. Yapay zekâ asistanı/MCP sunucusu kendisi M3+ (F-014). | Öğrencinin isteği; şimdi ucuz, sonradan pahalı. Skia shader'ları dosya/ağ erişemez → yapay zekânın yazdığı efekt güvenli |
| K-017 | 2026-10-22 | **Parametreler koddan + prelude + tohum:** kullanıcı parametresi = uniform satırı + `// @label @min @max @default @desc` (renk: `half3` + `@color`); `_prelude.sksl` yardımcıları her efektin başına; hata satırı düzeltmesi; standart `uSeed`, `uFrame`; motor tarafı `Mix`; zarf eğrisine `bounce`. Video: sabit fps okuma (VFR), BT.709 renk etiketleri, `-c:a copy`, iptalde yarım dosya silinir. Tablolar: `IsPublic`, `SourceUrl`, `License`, `PackItems.Mix/Seed`. (Hepsi başmühendis tarafından derlenip denendi.) | Başka projenin LLM önerileri değerlendirildi; ucuz ve sonradan pahalı olanlar alındı |
| K-018 | 2026-10-22 | **Çözünürlükten bağımsızlık:** `@unit px` parametreleri "1080p pikseli"dir; motor `× uResolution.y/1080` ile ölçekler. Standart `uScale` uniform'u koddaki piksel sabitleri için. Belgelerde konum/boyut 0–1. | Önizleme 480p, dışa aktarma 1080p: sabit 12 px'lik shake dışa aktarmada 2,25 kat zayıf görünürdü (önizleme ≠ çıktı) |
| K-019 | 2026-10-22 | **Tek dosya efekt (ISF tarzı):** `.sksl` = `/*{ JSON üst bilgi }*/` + `// @` işaretli uniform'lar + kod. JSON'da `*/` yasak. DB'de `SkslCode` asıl kaynak, `DescriptorJson` türetilmiş önbellek. Her efektin `Code`'u var (`^[a-z][a-z0-9_]*$`); kullanıcı efektine `user/<code>` ile başvurulur; UX (UserId, Code). | LLM tek dosya yazar, kullanıcı tek kutuya yapıştırır, paylaşım tek dosya; ISF biçimini LLM'ler tanıyor. Spike B-003 |
| K-020 | 2026-10-22 | **Başsız çekirdek + komut sözleşmesi:** `MyProject.Engine` (UI/DB bilmez) = `ProjectDocument` + `EditorSession` + `Renderer`. Komutlar **kendini tanıtan bir kayıttan** gelir (ad, açıklama, argüman şeması). `Batch` atomiktir ve tek geri alma adımıdır. Geri alma **belge görüntüsüyle** (her komuttan önce JSON kopyası), ters-komut kodu yok. Hatalar `{code, message, hint}` + "bunu mu demek istediniz". Sorgular: `DescribeProject` (metin), `RenderFrame(ms)` (PNG). **`tools/vfxcli` M1'e çekildi.** | LLM'ler WinForms'a tıklayamaz: worker'lar ve ileride öğrencinin LLM'leri her özelliği CLI ile uçtan uca doğrular. Piyasadaki ajan-editörlerin ortak deseni (komut listele → çalıştır/toplu → kare render ile doğrula) |
| K-021 | 2026-10-22 | **Belge kuralları:** kalıcı metin kimlikleri (`fx_1`; belgede `idCounters`, kimlik ASLA yeniden verilmez); efekte `code` ile başvuru; dış biçimlerde tamsayı ms + birim soneki; her JSON'da `schemaVersion` + yükseltme fonksiyonu; paket projeye **kopyalanır** (`sourcePackId`); tohum oluşturulurken atanır ve saklanır (0 değil); OTIO'ya yakın adlar; parametre değerinde keyframe için yer. | Karışık birim ve sıra-numarasıyla başvuru LLM hatalarının başlıca kaynağı; kendi kendine yeten proje = belirlenimli çıktı; aynı tohumlu iki shake aynı titrer |
| K-022 | 2026-10-22 | **LLM'e açık depo:** kökte `CLAUDE.md` (kod kuralları, katmanlar, tuzaklar, kontrol komutu) — Claude Code her oturumda kendiliğinden okur; `check.ps1` tek kalite kapısı (derleme + tüm `tools/*Sandbox`); `docs/EFEKT_YAZMA.md` efekt biçiminin tek tanımı. Worker promptları bu üçüne atıf yapabilir (`_PLANLAMA` hâlâ okunmaz, K-013). | Promptlar kısalır ve tekrar etmez; öğrencinin ileride kendi LLM'leri kuralları ve efekt biçimini hazır bulur |
| K-023 | 2026-10-22 | **İçe aktarma = çalışma kopyası:** her video ilk açılışta bir kez normalleştirilir: CFR (en yakın standart rasyonel fps), rotasyon uygulanmış, kare piksel, SDR BT.709 (HDR ise `zscale`+`tonemap`), yuv420p 8-bit, çift boyut, kısa GOP (`-g` = fps/2), tek AAC 48 kHz stereo, t=0, en fazla 1920x1080 (dikeyde 1080x1920; 4K CPU render için çok yavaş). Önbellek `%LOCALAPPDATA%\VideoEfektEditoru\media\<anahtar>.mp4` (anahtar: yol+boyut+değişme zamanı). Önizleme, render ve dışa aktarma yalnız bu kopyayı okur; proje orijinal yolu da saklar. | Kdenlive/Shotcut'ın "edit-friendly" dönüştürmesi: VFR, rotasyon, SAR, HDR, uzun GOP, garip ses tek yerde çözülür; geri kalan her kod temiz girdi varsayar (RISKLER A1–A6, B1) |
| K-024 | 2026-10-22 | **Zaman eşlemesi:** fps her yerde rasyonel (`FrameRate {Num, Den}`, ffmpeg'e `"30000/1001"`), `double` saklanmaz. Belge ms tutar (K-021); render kare dizinine bağlıdır. Tek `TimeMap`: kare = ⌊ms·Num/(1000·Den) + 0.5⌋, kare zamanı = kare·1000·Den/Num ms. | 29.97'de ms/double çevirisi saatte 3,6 sn kayar; önizleme ve çıktı aynı kare ızgarasında kalmalı (RISKLER C1) |
| K-025 | 2026-10-22 | **İş parçacığı ve süreç modeli:** tek render iş parçacığı Skia'nın ve kare okuyucunun sahibidir; UI yalnız bitmiş kareyi alır; belge render'a değişmez kopya olarak gider; paylaşılan değişebilir durum yok. Önizleme önbelleği yalnız efektsiz çözülmüş kareleri tutar. Render döngüsünde kare boyutlu `new byte[]` yok (tampon yeniden kullanımı). Tüm ffmpeg süreçleri **Job Object**'e (`KILL_ON_JOB_CLOSE`) bağlıdır. | OpenShot'un çökmelerinin ana kaynağı çok iş parçacıklı önbellek yarışları; LOH parçalanması; yetim ffmpeg (RISKLER D1–D3, D5) |
| K-026 | 2026-10-22 | **Kayıt ve geri al güvenliği:** atomik kayıt (`.tmp` → doğrula → `File.Replace` + `.bak`); açılışta şema doğrulama; otomatik kayıt da aynı yoldan, kurtarma yalnız önerilir. Geri al birleştirme: aynı hedef + aynı özellik + art arda + ≤ 1 sn → tek adım; geçmiş sınırı 200. | Kdenlive 23.04 bozulmaları ve kurtarma hataları; kaydırıcı başına yüzlerce geri al adımı (RISKLER E1–E3) |
| K-027 | 2026-10-22 | **BLL → Effects bağımlılığı + paket köprüsü:** BLL, kullanıcı efektini kaydederken `EffectDescriptor.Parse` + `EffectCompiler.Compile`, preseti kaydederken `PresetValues.TryParse` ile doğrular ve DB'ye normalleştirilmiş JSON yazar. `PackService.GetPackPlacementJson` paketi Engine'in `placePack` komut argümanına çevirir (DB ↔ editör tek köprü). Engine DB bilmez, Effects DB bilmez. | Geçersiz efekt/preset veritabanına hiç girmesin; DB ile editör arasında tek, test edilebilir sözleşme |
| K-028 | 2026-10-22 | **Ekranlar şimdi sade, görsel cilalama sonra; sistem ona hazır + başmühendis worker başlatır:** (1) Yol haritasındaki ekranlar (G16 editör, G08 preset, G09 paket, G10 zaman çizgisi, G11 dışa aktarma) M1 sırasıyla, **sade ama tam çalışır** yapılır; ertelenen yalnız GÖRSEL güzelleştirme (renk, düzen, ikon, animasyon). Login/kayıt formları olduğu gibi kalır. (2) Sonraki tasarım aşaması ucuz olsun diye: iş mantığı formda yok (K-016/K-020 zaten); yeni formlar renk/yazı tipi/boşluk değerlerini yalnız ortak `UiTheme` sınıfından alır (sabit renk/font yazılmaz); tekrar eden parçalar UserControl olur (parametre paneli, efekt listesi, zaman çizgisi). Böylece görünüm değişikliği tek yerden yapılır; gerekirse arayüz teknolojisi bile değişebilir, Engine etkilenmez. (3) Başmühendis worker oturumlarını kendisi açar (Sonnet, effort medium/high), bağımsız görevleri paralel yürütür, bitince inceler. | Öğrencinin kararı: "tasarım güzelleştirmesi sonra; şimdi basit olması sorun değil, o kısımlara gireceğiz, sistem ona hazır olsun"; M1 gösteriminde çalışan editör ekranı şart |
| K-029 | 2026-10-22 | **Editör düzeni CapCut tarzı + katmanlı, sürükle-bırak zaman çizgisi (M1):** sol kütüphane (Efektler/Presetler/Paketler, aranabilir kartlar, sürükle kaynağı), orta önizleme + oynatma, sağ Parametreler (ItemInspector), alt zaman çizgisi (cetvel, kırmızı oynatma kafası, işaret satırı, her efekt öğesi kendi satırında çubuk — yukarıdan aşağı = zincir sırası, en altta video izi). Etkileşimler mevcut komutlara eşlenir: bırak → addEffect/placePack, yatay sürükle → setItem startMs, sağ kenar → setItem envelope.holdMs, dikey sürükle → moveItem, Delete → removeItem, M → addMarker; Ctrl+tekerlek yakınlaştırma, oynatma kafası/işaretlere yapışma. **Engine değişmez.** Küçük resim şeridi ve ses dalga formu M2. Görevler: G10a (TimelineView UserControl), G11 (dışa aktarma diyaloğu) paralel; sonra G10b (kütüphane paneli + düzen + bırakma). | Öğrencinin isteği: "tasarım sonra ama özellikler hazır olmalı; diğer editörlere benzesin, katmanlar ve sürükle-bırak olsun". CapCut/Resolve/Premiere/Kdenlive ortak 4 bölge düzeni; öğrenmesi en kolay olan CapCut |
| K-030 | 2026-10-22 | **Görsel tasarım aşaması M1'e çekildi:** "yumuşak modern" (yuvarlak köşe 8 px, düz yüzey, gölge yok, tek vurgu rengi), **koyu + açık tema, kullanıcı seçer** (varsayılan koyu; tercih `%LOCALAPPDATA%\VideoEfektEditoru\settings.json`). Belirteçler UiTheme'de (WCAG: metin ≥ 7, soluk metin ≥ 4.5), kontrol kiti `MyProject.UI\Controls\` (RoundButton, CardPanel, ModernSlider, NumberBox, SegmentedTabs, ToggleSwitch, ColorSwatch), `UiTheme.Apply` özyinelemeli. Yeniden tasarlanan ekranlar: Parametreler paneli, preset/paket düzenleme, editör, diğer yeni ekranlar; **hocanın formları (giriş/kayıt/ana menü) değişmez**. Efekt/preset kartlarının küçük resmi editörde **açık videonun karesinde** (video yoksa SampleFrame). Görevler G21 (temel) → G22 ‖ G23 ‖ G24. | Öğrenci: "çok dikdörtgen; yumuşak modern; ayarlar ve efekt tanıtım görselleri kötü"; seçimleri soruyla alındı |
| K-031 | 2026-10-28 | **Düzeltmeler (öğrenci):** (1) Giriş/kayıt/parola/kullanıcı yönetimi kodu ve formları HOCANIN DEĞİL: hoca kılavuzla "böyle yapacaksınız" dedi, öğrenci başka bir LLM ile yazdı. Bu kod korunur (güvenlik kodu görev açıkça istemedikçe değişmez, "Kılavuz Madde N" yorumları kalır) ama sahibi öğrencidir; düzeltme kararı öğrencinin. (2) **K-030 değişti:** ana ekranlar ve giriş/kayıt formları temaya girer (yalnız renk, yerleşim aynı) — G36. (3) **Takvim:** ilk gösterim 4 Kasım değil, **Aralık'a kadar süre var**; acele yok, M2 + eksikler (EKSIKLER_2026-10-28.md) sırayla. (4) Öğrencinin daha önce yazdığı fikirler (FIKIRLER, EKSIKLER: keyframe, kes/kırp, ikinci video, ses ayarı, matematikle ses, Fourier, PIN, roller…) unutulmaz; her plan bunlardan seçer. | Öğrencinin 2026-10-28 açıklaması |
| K-032 | 2026-10-28 | **Öğrenci kararları (mimari v2 tartışması sürüyor, MIMARI_ONERI_v2.md):** (1) Ana ekranda Presetlerim/Efektlerim/Paketlerim yerine **tek "Kütüphanem"** penceresi (sekmeler; CRUD aynen) + **"Projelerim"** (son projeler, Yeni proje). (2) Arayüzde "Paket" adı **"Kombo"** olur (DB tablosu Packs aynı); zaman çizgisinde aralık seçme aracıyla "Kombo olarak kaydet". (3) Arayüz geri bildirimi: Oynat/ses/tam ekran **simge** + ipucu; sayı kutuları yerine rahat **kaydırıcılar**; her parametrede **"Göster"** (değeri en küçükten en büyüğe otomatik süpür). (4) Mimari v2'nin (şema 2) başlaması öğrenciyle belge okunduktan sonra. "Zamanlayıcı"nın anlamı açık. | Öğrencinin 2026-10-28 cevapları |
| K-033 | 2026-10-30 | **Mimari v2 onaylandı + sıra (MIMARI_ONERI_v2 §8):** Dalga A G37 (ProjectDocument v2, render yok) ‖ G38 (kit) ‖ G39 (A2 + bilerek-boz) → B Compositor + ışık v2 + AudioMixer → C TimelineView v2 + yazı/altyazı + analiz katmanı → D niyet komutları + MCP doğrulama + Kütüphanem → Aralık demosu "her vuruşa flaş + sarsıntı, 9:16". Dışa aktarma CPU'da kanonik, GPU yalnız önizleme (sonra); netstandard2.0 Dalga B öncesi BM denemesiyle karar; DAL soyutlanmaz ama SQL Server'a özgü özellik eklenmez; ışık karışımı lineer uzayda + yumuşak tavan. VFX Factory'den yalnız öğrencinin üretimi ve MIT/CC0 (dosyada source + license); "3 GB" maddesi kapandı (öğrencinin başka projesi). | Öğrencinin 2026-10-30 onayı ("promptları yaz ver") |
| K-034 | 2026-10-30 | **Worker modeli yeniden Sonnet** (`claude-sonnet-5-5`): 2026-10-23'teki "Opus 5.5 medium" isteğinin yerine geçer. Dalga A'nın üç Opus worker'ı oturum sınırına takıldı; yarım işleri Sonnet sürdürür, **öğrenci "ver" deyince**. | Öğrencinin 2026-10-30 kararı |
| K-035 | 2026-10-30 | **Plan ekleri:** (1) G48 C dalgasına: önizlemede dönüşüm tutamakları + kamera kontrolü + maske arayüzü (modeli ve motoru vardı, arayüz görevi yoktu). (2) Fourier ve matematikle ses bekler, sonra konuşulur. (3) **G49, Dalga A commit'inden hemen sonra:** CapCut tarzı proje akışı. Proje altyapısı (G26: .vfxproj, Ctrl+S, Son projeler, otomatik kayıt) VAR ama "Proje ▾" menüsünde gizli, vurgulu düğme "Dışa Aktar…"; öğrenci kaydetmeyi dışa aktarma sanıyor. Hedef: görünür Kaydet, ana ekranda Projelerim (kullanıcı başına), Dışa Aktar ile Kaydet'in ayrımı net. Projelerim G47'den G49'a alındı. | Öğrencinin 2026-10-30 geri bildirimi; BM kod incelemesi |
| K-036 | 2026-11-03 | **GLSL ve medya öne alındı:** (1) G33 Dalga B2'ye: dönüştürücü bitir + yalnız lisansı izinli 29 shader (18 MIT + 11 CC0; dosyada source + license) kütüphaneye + kullanıcının kendi GLSL'ini yapıştırdığı ekran. "lisans yok" 271 ALINMAZ (tüm hakları saklı); CC BY-NC-SA 36 öğrencinin kararına kalır (ticari değil + aynı lisans + atıf koşuluyla). (2) Görsel/PNG klibi "Sonra"dan çıktı: G40 çizer, G43 "medya ekle" (ikinci video + görsel) arayüzü. (3) Dalga B alt adımlara bölündü (en fazla 2 worker): B1 G40 ‖ G49, B2 G41 ‖ G33, B3 G42. | Öğrencinin 2026-11-03 isteği; lisans kuralı K-012 |
| K-037 | 2026-11-03 | **(1) Eğri kütüphanesi + zarf v2 (G50, B2):** bugün yalnız sönüm eğrisi seçilebiliyor (exp/linear/smooth/bounce), yükseliş şekli sabit, tutma düz. Hedef: yükseliş, tutma, sönüm her biri ayrı eğri; Penner ailesi (sine/quad/cubic/quart/quint/expo/circ/back/elastic/bounce × in/out/inOut ≈ 30) + step + **özel Bezier** (iki tutamaklı, CSS cubic-bezier gibi); tutmada isteğe bağlı nabız/titreşim. Aynı eğri kütüphanesi keyframe (Animatable `ease`) ile ORTAK. Eski `curve` alanı = sönüm eğrisi olarak okunur (geri uyum). **(2) Shader tekniklerinden kendi efektlerimiz (G51, C):** öğrenci izin verdi: 271 lisanssız + 36 NC-SA shader'ın KODU alınmaz/çevrilmez, MATEMATİĞİ ve fikri öğrenilip kendi SkSL efektlerimiz yazılır (fikir telifli değil, kod ve özgün ince ayar telifli). Kaynak: VFX Factory `lab\bilgi\shader_bilgi\` 97 teknik kartı (öğrencinin üretimi, 330 shader'dan). Kural: worker teknik karttan çalışır, kaynak shader'dan satır/sabit kopyalamaz; efekt üst bilgisine `inspiredBy` (teknik adı) yazılır; fabrika yöntemi (parametrik aile → tohumla çeşit → öğrenci seçer). | Öğrencinin 2026-11-03 cevabı |
| K-038 | 2026-11-03 (öğrenci onayladı) | **GPU çizim (Skia OpenGL), CPU yedek.** BM ölçümü (deneme_kodu\gpu_hiz_20261103, 1080p, 12 efekt): CPU tek iş parçacığı 19–299 ms/kare (zoomblur/motionblur ~300); zayıf çekirdekte (E-core) 21–469 ms. **Tümleşik Intel UHD** ile (varsayılan GL bağlamı bunu seçti; RTX 5060 değil!) toplam 11–16 ms: yükleme ~2,5 + çizim 1,6–6,2 + indirme ~7,4 ms. Yani zayıf GPU bile 2–20 kat hızlı; asıl maliyet kare taşıma. Piksel farkı: çoğu efektte en çok 1/255; hash/gürültü kullananlarda (filmgrain %4, heathaze %0,4 pikselde) büyük fark → `fract(sin(x)*büyük)` hash'i GPU'da kararsız. Öneri: (1) önizleme + dışa aktarma Skia GPU yüzeyinde, GPU yoksa/başarısızsa otomatik CPU; (2) kare GPU'da kalır: bir kez yükle, bütün zincir + compositor GPU'da, bir kez indir (önizlemede indirme yok, doğrudan ekrana); (3) altın kareler ve testler CPU'da (bayt aynılık); dışa aktarmada "tam doğru (CPU)" seçeneği; (4) prelude hash'i tamsayı tabanlı (PCG/xxhash tarzı) yapılır → GPU/CPU ve cihazlar arası tutarlı (G41); (5) zayıf makine ölçütü: Intel UHD + E-core sayıları kapı. | Öğrenci: "hız denemesi yapalım; benim bilgisayar iyi, başka bilgisayarda düşük olur, iyi optimize et" |
| K-039 | 2026-11-04 (öğrenci: "Kabul") | **GPU/CPU parite kapısı iki yerde gevşek:** eşik efektleri (dither, halftone: ort ≤ 1,5/255, >2 olan ≤ %15) ve Compositor kenar pikselleri (dönmüş/ölçekli katman kenarı: >2 olan ≤ %3, ort ≤ 0,5). Doğası gereği (eşik kıyısında yuvarlama, kenar yumuşatma farkı); ayrıntılı (xor) girdi stres raporu olarak kalır. Altın kareler ve testler CPU'da bayt aynı kalır. Yeni efektlerde kural: **piksel merkezine örnekle** `(floor(p/b)+0.5)*b` → EFEKT_YAZMA (G41/G51). | G54 raporu; BM Oturum 13 önerisi |
| K-040 | 2026-11-04 (öğrenci) | **Proje dosyası (F01–F11) ve güvenlik uyumu RAFTA.** Yönerge/formlar okundu, eksikler `_PLANLAMA\PROJE_DOSYASI_PLANI.md`. Öğrenci: kurulumda otomatik Admin/User hesabı ve 15 dk hareketsizlik "bizde olmaz, video editörüyüz"; talep sınırı + 5 hatalı giriş "olabilir"; diğerleri belki. **Şimdi yapılmaz; öğrenci isteyince düşünülerek yazılır.** BM kendiliğinden görev açmaz. | Öğrenci: "şuan yapmıcaz kalsın, ben ne zaman istersem" |
| K-041 | 2026-11-04 (öğrenci isteği, BM tasarımı) | **Kontrol v2 = G57.** Efekt, katman, video ve fotoğraf ekranda tutulup sürüklenebilir; efekt biçimi v3 (`@choice`, `@int`, `@group advanced`, `@dice`, üst bilgide `handles` + `styles`), motor komutları `applyStyle`, `randomizeParams`, `applyAnimation`, `fitClip`, klipte `blend`. **G57-A** (efekt biçimi + ilk parti efekt + G41-b sparks hızı) B4'te G42 ile paralel; **G57-B** (Engine\Gizmo + önizleme tutamakları + LayerInspector) C2'de G43'ten sonra, **G48'in yerine**. Ertelenen: tracking, krom anahtar, path maske, stabilize, ters/dondur (C30+). Görev: GOREVLER\G57_kontrol_v2.md |
| K-042 | 2026-11-04 (öğrenci onayı) | **Aralık'a eklenenler (MIMARI §9.5):** G58 glow/bloom (çok geçişli efekt) G51 dalgasında; G60 modülatör (parametre ← ses/vuruş/LFO) G45'ten sonra, G46'dan önce; G59 üretici katman G57-B'den sonra, zaman kalırsa. **G63 renk anahtarı** (arka plan kaldırma v1: herhangi renk — kutu / damlalık / Otomatik kenar rengi; siyah-beyaz zemin parlaklıkla; MIMARI §9.6) G57-B'den sonra (alfa + ikinci video gerekir). Efekt örneğine kullanıcı `blend` seçimi G57-B'ye eklenir. Tek tek, sırayla. G61/G62, 3D, izleyici, LUT, düğüm grafiği, mobil = Aralık sonrası. |
| K-043 | 2026-11-05 (öğrenci) | **Efekt kalitesi sonraya, editör önce:** "kıvılcımlar zaten o kadar iyi değil… effectleri sonra da düzeltebiliriz, diğer önemli şeyleri halledelim". sparks `HeavyByDesign`'a (250) alındı, yeniden tasarım sonra. Öncelik: kurgu/editör yetenekleri (C1 G43 ‖ G44, C2 G57-B ‖ G45, G63, G60). Efekt kalitesi turu (sparks, ışık ailesi rötuşları, G51/G58) bunlardan sonra toplu. |
| K-013 | 2026-10-21 | **Süreç hafif tutulur:** worker promptları kendi kendine yeter ve gereken kuralları içinde taşır; worker `_PLANLAMA`'yı okumaz (yalnız kendi görev dosyası). Hedefler **sayı ile** verilir ("genlik 12 px, 0.3 sn'de sönsün"), "güzel olsun" yasak. Belgeler kısa; çalışan demo önce. | VFX Factory'nin en pahalı dersi: uzun belge + kanıt ritüeli israfı |

## 7. Açık sorular / riskler

| No | Konu | Durum |
|---|---|---|
| S-001 | Kayıt formu ile "yalnızca Admin kullanıcı oluşturur" (Kılavuz Madde 3, 7) çelişkisi. | **KAPANDI → K-009** (öğrenci kararı: kısıt kaldırıldı) |
| S-002 | Hocanın kılavuz metni elimizde yok. Varsa `_PLANLAMA/` altına konmalı (madde numaraları kodda geçiyor). | AÇIK |
| S-003 | `SkiaSharp.Views.WindowsForms` 3.116.1'in net48 desteği — derlemede doğrulanacak (G06). Olmazsa: `SKBitmap` → `System.Drawing.Bitmap` kopyalayıp `PictureBox`. | AÇIK, düşük risk |
| S-004 | Çok uzun videolarda bellek: kareler asla toplu tutulmaz, akış (stream) olarak işlenir. | Tasarım kuralı |
| S-005 | "Yeşil ekrana efekt pişirme" fikrinde **bozma (distortion) efektleri pişirilemez** (bkz. FIKIRLER.md F-004). Mimari buna göre iki tür varlık tutar. Işık efektleri siyah zemin + add/screen (K-011). | Not edildi |
| S-007 | **Video ve sistem tuzakları:** ayrıntılı risk kaydı **[RISKLER.md](RISKLER.md)** (A–G, ~35 madde, kaynaklı). Ek olarak: premul alfa (M3 katmanlarda kenar halesi), kullanıcı shader'ının ağırlığı (G12: 64x64 deneme render'ı ile süre ölçümü). | RISKLER.md |
| S-006 | **Belirlenimlilik:** aynı video + aynı preset → aynı çıktı. Rastgelelik (glitch) yalnızca `hash(kare no, tohum)` ile; `Random` yok. Test, kodlanmış mp4 üzerinde değil **işlenmiş ham kareler** üzerinde yapılır (x264 çıktısı sürüme/thread'e göre değişebilir). | Tasarım kuralı |

## 8. Kalite kapıları (her görev için)

1. `powershell -File check.ps1` → derleme **0 hata** ve tüm sandbox'lar GEÇTİ (uyarılar raporda listelenir).
2. Hocanın mevcut akışı bozulmadı: login → admin/user ana form açılıyor.
3. Yeni SQL yalnızca parametreli. Yeni servis metotlarında sahiplik kontrolü var.
4. Görev dosyasındaki "Bitti sayılır" maddelerinin hepsi raporda ✅/❌ ile işaretli.
5. Görev dışı dosya değişmedi (`git status` raporda).

## 9. Başmühendis kendine notlar

- Öğrenci Türkçe konuşur; belgeler ve görevler Türkçe. Kod tanımlayıcıları İngilizce (mevcut kod gibi), yorumlar Türkçe.
- Öğrenci öğrenmek istiyor: formül → görsel etki açıklaması her efekt görevinde zorunlu.
- Kapsam disiplini: Faz 1'e yeni özellik eklenmez; fikirler FIKIRLER.md'ye gider.
- Token disiplini: görevler küçük ve net; worker'a gereksiz geniş okuma yaptırma, ilgili dosya yollarını ver.
- Görsel hedefler sayıyla: genlik px, süre ms, renk hex. Mümkünse "referans kare/klip" ver (K-013).
- Bu belge uzarsa kısalt: eski/kapanmış maddeleri tek satıra indir.
- Kardeş proje: **VFX Factory** (öğrencinin, ayrı başmühendisi var). Ortak dil: dalga × zarf, paket = öğe + zaman kayması + şiddet. Köprü Faz 2–3 (K-012).
- **Pratik dersler (2026-10-22, 4 dalga boyunca):**
  - Worker'ı başlattıktan sonra `get_session` ile effort'u doğrula (kırpılıyor; §3). Worker "koşu bitince devam ederim" diye turu bitirebilir:
    takıldığından şüphelenirsen süreç CPU süresine bak (artmıyorsa kilitlenme) ve worker'a mesajla söyle.
  - Hız sorununda "makine yavaş" deme — ölç: boyut/zaman taraması, çekirdek bağlama, A/B (B-006: gerçek neden Windows güç kısma).
  - Paralel check.ps1'ler ortak `%TEMP%\<Ad>Sandbox` klasörlerini siler → sahte KALDI; hız kapıları yalnız `VFX_PERF_STRICT=1` iken kapı.
  - Öğrenci MyProject.UI.exe'yi açık tutarsa derleme kilitlenir: worker KAPATMAZ, öğrenciye sorulur.
  - UI sandbox'ları gerçek `Application.Run` mesaj döngüsünde çalışmalı (konsolda await sonrası havuz iş parçacığı → STA hatası/kilitlenme).
  - UI işini PNG'ye (DrawToBitmap) kendin bakarak onayla; G07'de dar panelde kaydırıcı 20 px'e sıkışmıştı, testler geçiyordu.
  - Aynı UI dosyasına iki worker: ortak dosya içeriğini iki promptta birebir ver (UiTheme, MainMenuExtras kalıbı), "düzenlemeden hemen önce yeniden oku" kuralı.
  - **DrawToBitmap PNG'si gerçek ekranı göstermeyebilir** (G25): yerli başlık/kaydırma çubuğunu ve çocukların z-sırasını yanlış çizer (ipucu metni PNG'de
    görünüp gerçekte TextBox'ın altında kalıyordu). Görsel onay için `tools\Shared\ScreenCapture` (PrintWindow PW_RENDERFULLCONTENT) ile `screen_*.png`'ye bak;
    CopyFromScreen bu oturumda pencereyi göremedi (masaüstünü yakaladı).
  - Paralel 2–3 worker'ın check.ps1 KALDI'ları çoğunlukla ortak %TEMP%/ffmpeg çakışması: karar her zaman BM'nin tek başına strict koşusu.
  - **(2026-11-06, G43-c) Arayüz görevinde "temel davranış listesi" yaz:** G43 promptu özellikleri saydı ama fare gezinmesini (tekerlek yönü, orta tuş, görünür yakınlaştırma,
    otomatik kaydırma), sağ tık menülerinin tamlığını ve kopyala/yapıştırı saymadı; testler sentetik olayla geçti, öğrenci "fareyle kontrolüm yok" dedi. Her UI promptunda CapCut/Premiere'in
    o ekrandaki temel davranışlarını tek tek yaz + "ekranda nerede görünür" sütunu.
  - Worker oturum sınırına takılırsa yarım değişiklik ağaçta kalır: aynı oturuma "kaldığın yerden devam, önce git status" mesajı yeterli (G25).
