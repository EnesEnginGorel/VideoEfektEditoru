# G06 · `MyProject.Engine` çekirdeği: proje belgesi + komut katmanı + geri al

| Alan | Değer |
|---|---|
| Dalga | 2 |
| Bağımlılık | G04 ✅, G05 ✅ |
| Boyut | büyük |
| Durum | 📝 prompt hazır |

> **Öğrenciye:** `PROMPT` bölümündeki ``` içini yeni bir sohbette Sonnet'e yapıştır. Bitince bana "G06 bitti" de.
> G03 ve G17 ile aynı anda yürütülebilir. Editörün "beyni": arayüz, komut satırı ve ileride yapay zekâ hep bunu kullanacak.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku (kurallar, tuzaklar, check.ps1). Bu promptla çelişirse bu prompt geçerlidir.
- Efekt biçimi: C:\Proje\docs\EFEKT_YAZMA.md (bilgi için; değiştirme).
- Kullanacağın hazır kod (oku, DEĞİŞTİRME): C:\Proje\MyProject.Effects (EffectDescriptor, EffectParam, EffectMeta, EnvelopeSpec,
  PresetValues, BuiltInEffects) ve C:\Proje\MyProject.Video\FrameRate.cs.
- Aynı anda başka worker'lar çalışıyor olabilir (G03: DAL/BLL, G17: MyProject.Video). Onların dosyalarına dokunma;
  check.ps1 onların yarım işi yüzünden kalırsa raporda belirt.

## Görev
Video editörünün arayüzden BAĞIMSIZ çekirdeğini yaz: proje belgesi (ProjectDocument), komut katmanı (EditorSession),
geri al/yinele, atomik kayıt, zaman eşlemesi. Bu katman WinForms'u, veritabanını ve render'ı (Skia çizimi, ffmpeg) BİLMEZ.
Render ve komut satırı aracı (vfxcli) sonraki görevde bunun üstüne kurulacak.

Neden böyle: kullanıcının her eylemi (efekt ekle, parametre değiştir, paketi yerleştir) adlı bir KOMUT + JSON argümandır.
Form, komut satırı ve ileride yapay zekâ (LLM) aynı komutları gönderir; iş mantığı tek yerde olur. Geri al/yinele ve
"LLM'in yaptığı değişikliği tek tuşla geri al" bundan bedavaya gelir. Komutlar kendilerini tanıtır (ad, açıklama, argüman
şeması) ki bir LLM onları listeleyip doğru kullanabilsin; hatalar makinece okunur ve düzeltme ipucu verir.

## Oluşturulacak proje: C:\Proje\MyProject.Engine\MyProject.Engine.csproj
- net48 class library, SDK tarzı, LangVersion 7.3. NuGet: Newtonsoft.Json 13.0.3.
  ProjectReference: ..\MyProject.Effects\MyProject.Effects.csproj, ..\MyProject.Video\MyProject.Video.csproj (yalnız FrameRate için).
- dotnet sln MyProject.sln add ... ve dotnet sln MyProject.slnx add ... ile ekle. Eklemeden ÖNCE ve SONRA `dotnet sln MyProject.sln list`
  çalıştır: başka görevlerin eklediği projeler listede kalmalı (sen yalnız ekle, hiçbir şeyi silme).

### 1) Belge modeli (ProjectDocument.cs ve yanındakiler) — JSON alan adları BAĞLAYICI (camelCase)
{
  "schemaVersion": 1,
  "fps": "30/1",                                   // FrameRate metni ("30000/1001" gibi); belgede double YOK
  "media": { "path": "C:\\...\\klip.mp4", "durationMs": 12400, "width": 1920, "height": 1080 },   // null olabilir
  "tracks": [ { "id": "trk_1", "kind": "effects", "items": [
      { "id": "fx_1", "effect": "shake", "label": null, "startMs": 3200, "seed": 48211, "intensity": 1.0, "mix": 1.0,
        "params": { "amplitude": 20, "color": "#FFE0A0" },
        "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" },
        "sourcePackId": null } ] } ],
  "markers": [ { "id": "mk_1", "atMs": 3200, "label": "vuruş" } ],
  "idCounters": { "fx": 1, "mk": 1 }               // verilmiş en son numara; kimlikler ASLA yeniden kullanılmaz
}
- Sınıflar: ProjectDocument { int SchemaVersion; string Fps; MediaRef Media; List<Track> Tracks; List<Marker> Markers;
  Dictionary<string,int> IdCounters },
  MediaRef { Path, long DurationMs, int Width, int Height }, Track { Id, Kind, List<EffectItem> Items },
  EffectItem { Id, Effect, Label, long StartMs, int Seed, double Intensity, double Mix, JObject Params, EnvelopeData Envelope, int? SourcePackId },
  EnvelopeData { int AttackMs, HoldMs, DecayMs; string Curve }, Marker { Id, long AtMs, Label }.
- Yeni belge: ProjectDocument.CreateEmpty(FrameRate fps) → schemaVersion 1, tek "effects" izi trk_1, media null.
- M1'de tek iz vardır; Items listesinin SIRASI efekt zincirinin sırasıdır (önce bükme sonra renk ≠ tersi), zamana göre değil.
- Her öğenin envelope'u HER ZAMAN doludur (oluşturulurken efektin varsayılanından kopyalanır): belge kendi kendine yeter.
- string ToJson(): girintili, alan sırası yukarıdaki gibi, sayılar InvariantCulture. Aynı belge → bayt bayt aynı JSON.
- static ProjectLoadResult Parse(string json): { bool Success; ProjectDocument Document; List<EngineError> Errors; List<string> Warnings }
  - Geçersiz JSON → INVALID_JSON (satır/konum ile). schemaVersion yok → SCHEMA_VERSION ("schemaVersion alanı eksik").
    schemaVersion > 1 → SCHEMA_VERSION ("Bu proje daha yeni bir sürümle kaydedilmiş (v2); bu sürüm v1'e kadar açabilir").
  - Sürüm yükseltme altyapısı: ProjectMigrations sınıfında Func<JObject,JObject>[] (indeks = kaynak sürüm). Şimdilik boş;
    Parse önce yükseltir sonra okur. (İleride v1→v2 eklenince eski dosyalar açılmaya devam eder.)
  - Kimlik çakışması, bilinmeyen kind, negatif zaman → anlaşılır hata.
- ProjectDocument Clone(): derin kopya (JSON gidiş-dönüşü yeterli).

### 2) Zaman eşlemesi (TimeMap.cs, static) — fps HER ZAMAN rasyonel (29.97'de double kayar)
- long FrameAtMs(FrameRate fps, long ms) = ⌊ms·Num/(1000·Den) + 0.5⌋ — tamsayı aritmetiğiyle hesapla (double değil).
- double MsOfFrame(FrameRate fps, long frame) = frame·1000·Den/Num.  double SecondsOfMs(long ms) = ms / 1000.0.

### 3) Efekt kaynağı (IEffectSource.cs)
- interface IEffectSource { EffectDescriptor Resolve(string effectRef); IReadOnlyList<string> Codes { get; } }  (bulunamazsa null)
- BuiltInEffectSource: BuiltInEffects.LoadAll() → "shake", "flash", "rgbsplit".
- UserEffectSource: kullanıcının efektleri dışarıdan verilir (ileride BLL'den): ctor(IEnumerable<EffectDescriptor>), kodları "user/<code>".
- CompositeEffectSource(params IEffectSource[]): sırayla arar; Codes birleşimi.
- EffectCatalog.ToJson(IEffectSource): her efektin EffectDescriptor.ToJson()'u bir JSON dizisinde (LLM'in "hangi efektler var?" sorusu).

### 4) Komut katmanı (EditorSession.cs, Commands\*.cs)
- EngineError { string Code; string Message; string Hint; string Path }  — Code SABİT listeden:
  INVALID_JSON, SCHEMA_VERSION, UNKNOWN_COMMAND, UNKNOWN_ARG, MISSING_ARG, BAD_TYPE, OUT_OF_RANGE, INVALID_VALUE,
  UNKNOWN_EFFECT, UNKNOWN_PARAM, INVALID_COLOR, NOT_FOUND, BATCH_FAILED.
  Message Türkçe ve tam ("'amplitude' 0..80 aralığında olmalı, verilen 120"); Hint düzeltme önerisi ("bunu mu demek istediniz: 'amplitude'?" —
  Levenshtein ≤ 2 en yakın aday; aday yoksa geçerli değerleri listele); Path hatalı yer ("args.params.amplitude", "batch[2].args.startMs").
- CommandResult { bool Ok; List<EngineError> Errors; List<string> Warnings; List<string> CreatedIds; long Revision; string ToJson() }
- CommandInfo { string Name; string Description; JObject ArgsSchema }  — ArgsSchema bir JSON Schema alt kümesi:
  {"type":"object","properties":{"startMs":{"type":"integer","minimum":0,"description":"..."}},"required":["effect","startMs"],
   "additionalProperties":false}. (İleride MCP aracı inputSchema'sı olarak AYNEN kullanılacak.)
- CommandRegistry: static IReadOnlyList<CommandInfo> All; static string ToJson() (komut listesi). Argüman doğrulaması bu şemadan
  yapılır (tür, zorunlu, bilinmeyen argüman → UNKNOWN_ARG + öneri, minimum/maximum) — her komutta tekrar yazma.
- EditorSession:
  - ctor EditorSession(ProjectDocument doc, IEffectSource effects, Func<DateTime> clock = null, int? randomSeed = null)
  - ProjectDocument Document { get; }  (salt-okunur kullan; değişiklik YALNIZ komutla)   long Revision { get; }
  - CommandResult Execute(string name, JObject args)
  - CommandResult Execute(string json): {"command":"addEffect","args":{...}} ya da bunların DİZİSİ (dizi = Batch).
  - CommandResult ExecuteBatch(JArray commands): ATOMİK — biri başarısızsa hiçbiri uygulanmaz (belge değişmez, revision artmaz),
    hata Path'i "batch[i]..." ve Code'u kendi kodu; başarılıysa TEK geri alma adımı.
  - bool CanUndo, CanRedo; bool Undo(); bool Redo(). Yeni komut redo geçmişini siler.
  - ProjectDocument Snapshot(): derin kopya (render iş parçacığına verilecek; paylaşılan değişebilir durum yok).
  - string DescribeProject(): LLM ve insan için kısa metin özet (biçim aşağıda).
  - event EventHandler<DocumentChangedEventArgs> Changed  (Revision, Reason: komut adı | "undo" | "redo")
  - Thread-safe DEĞİL (UI iş parçacığından çağrılır); bunu sınıf yorumuna yaz.
- GERİ AL = BELGE GÖRÜNTÜSÜ: her başarılı komut/batch'ten önce belgenin JSON kopyası geçmişe konur; Undo onu geri yükler.
  Ters-komut kodu YAZMA. Geçmiş sınırı 200 (en eski düşer).
- BİRLEŞTİRME (kaydırıcı sürüklemek yüzlerce adım olmasın): art arda gelen iki komut aynı ada (setParam ya da setItem), aynı "id"ye,
  setParam'da aynı "name"e sahipse ve aralarında ≤ 1000 ms varsa (clock ile ölç) ikincisi YENİ adım açmaz; Undo ikisini birlikte geri alır.
  Batch, undo, redo birleştirmeyi keser.
- Kimlikler: "fx_N", "mk_N" — N = idCounters[önek] + 1 ve sayaç belgeye yazılır. Silinen kimlik ASLA yeniden verilmez
  (LLM "fx_3'ü değiştir" dediğinde fx_3 hep aynı öğedir). Sayaç belgenin parçası olduğu için geri al onu da geri alır.
  Parse sırasında sayaç, belgedeki en büyük numaradan küçükse en büyük numaraya yükseltilir (elle düzenlenmiş dosyaya karşı).
- Tohum: seed verilmemişse 1..16777215 (2^24−1; shader'a float gider, daha büyüğü yuvarlanır) aralığında üretilir ve BELGEYE yazılır.
  System.Random burada serbest (render yolu değil); randomSeed verilirse tekrarlanabilir (testler için).

### 5) M1 komutları (ad, argümanlar; hepsi şemalı ve açıklamalı)
- setMedia {path:string, fps:string ("30/1"), durationMs:int≥1, width:int≥2, height:int≥2} → belgenin fps ve media'sı.
- addEffect {effect:string, startMs:int≥0, params?:object, envelope?:object, intensity?:number 0..4 (vars. 1),
             mix?:number 0..1 (vars. 1), seed?:int 1..16777215, label?:string, index?:int (zincirdeki yer; yoksa sona)} → CreatedIds ["fx_N"]
- removeItem {id}
- setParam {id, name, value}  (float param → sayı ve min..max; color → "#RRGGBB")
- setItem {id, startMs?, intensity?, mix?, seed?, label?, envelope?}  (en az bir alan)
- moveItem {id, toIndex:int}  (zincir sırası)
- placePack {atMs:int≥0, sourcePackId?:int, items:[{effect, offsetMs:int≥0, params?, envelope?, intensity?, mix?, seed?, label?}]}
  → her öğe startMs = atMs + offsetMs ile eklenir; HEPSİ ya da HİÇBİRİ; CreatedIds sırayla.
- addMarker {atMs, label?} → "mk_N";  removeMarker {id}
Doğrulama kuralları (hata, sessiz düzeltme YOK — LLM neyin yanlış olduğunu öğrensin):
- effect IEffectSource'ta yoksa UNKNOWN_EFFECT (+ en yakın kod önerisi, yoksa tüm kodların listesi Hint'te).
- params içindeki ad efektte yoksa UNKNOWN_PARAM (+ öneri). Aralık dışı → OUT_OF_RANGE (Hint: "geçerli aralık 0..80, birim px").
  Eksik parametreler belgeye EFEKTİN VARSAYILANIYLA yazılır (belge kendi kendine yeter).
- envelope: attackMs/holdMs/decayMs ≥ 0 tamsayı, toplam 1..60000; curve ∈ {exp, linear, smooth, bounce}. Eksik alanlar efektin varsayılanından.
- media varsa startMs/atMs < media.durationMs olmalı (OUT_OF_RANGE, Hint'te süre).
- Bilinmeyen argüman (ör. "strtMs") → UNKNOWN_ARG + "bunu mu demek istediniz: 'startMs'?".

### 6) DescribeProject() biçimi (BAĞLAYICI; testte birebir karşılaştırılacak)
Proje · v1 · 30/1 fps · medya: klip.mp4 (12.400 sn, 1920x1080)
Efekt zinciri (2):
  1. fx_1 shake      3.200–3.540 sn  amplitude=20 frequency=14  int=1 mix=1 seed=48211
  2. fx_2 flash      3.200–3.483 sn  strength=0.85 color=#FFE0A0  int=0.6 mix=1 seed=7
İşaretler (1):
  mk_1 3.200 sn "vuruş"
- Medya yoksa "medya: yok". Bitiş = startMs + envelope toplamı. Sayılar InvariantCulture, saniye 3 ondalık, parametreler efektteki sırayla.
  Efekt adı sütunu 10 karaktere boşlukla tamamlanır. Boş liste: "Efekt zinciri (0): —".

### 7) Atomik kayıt (ProjectFile.cs, static)
- void Save(string path, ProjectDocument doc): path + ".tmp"'ye UTF-8 (BOM'suz) yaz → geri okuyup Parse et (bozuksa .tmp sil, hata) →
  hedef varsa File.Replace(tmp, path, path + ".bak") yoksa File.Move. Yarım dosya ASLA hedefte kalmaz.
- ProjectLoadResult Load(string path): dosya yoksa anlaşılır hata; Parse + yükseltme.

## Oluşturulacak proje: C:\Proje\tools\EngineSandbox\EngineSandbox.csproj
- net48 konsol, PlatformTarget x64, LangVersion 7.3, MyProject.Engine'e ProjectReference. İki çözüme de ekle (yukarıdaki list kuralı).
- Argümansız çalışır; çıktılar %TEMP%\EngineSandbox (her çalıştırmada temizle). Her kontrol GEÇTİ/KALDI, sonda "TÜM KONTROLLER GEÇTİ", çıkış 0/1.
- Session'ları randomSeed: 42 ve sahte saatle (elle ilerletilen DateTime) kur.
  1. TimeMap: 30/1'de 1000 ms → 30, 33 ms → 1, 16 ms → 0, 17 ms → 1; 30000/1001'de 1001000 ms → 30000 (tam), MsOfFrame(30000) = 1001000.
  2. Boş belge → ToJson → Parse → ToJson: iki JSON bayt bayt aynı. schemaVersion yok / 2 / bozuk JSON → doğru Code'lar.
  3. Komut listesi: CommandRegistry.ToJson() 9 komut içerir; her birinin description'ı ve ArgsSchema'sı dolu; addEffect required = [effect, startMs].
  4. setMedia + addEffect shake @3200 (amplitude 20) → fx_1; envelope ve eksik frequency varsayılanla dolduruldu; seed 1..16777215 arası.
  5. Hatalar (her biri doğru Code + Hint içinde öneri): addEffect "shak" → UNKNOWN_EFFECT ("shake"); params {"amplitud":20} → UNKNOWN_PARAM ("amplitude");
     amplitude 120 → OUT_OF_RANGE (Hint "0..80"); "strtMs" → UNKNOWN_ARG ("startMs"); startMs eksik → MISSING_ARG; startMs "abc" → BAD_TYPE;
     color "kırmızı" → INVALID_COLOR; removeItem "fx_99" → NOT_FOUND; komut "addEfect" → UNKNOWN_COMMAND ("addEffect");
     startMs 99999 (medya 12400) → OUT_OF_RANGE. Hatalı komutların HİÇBİRİ revision'ı artırmadı.
  6. placePack @3200: shake@0, flash@0 (color #FFE0A0, intensity 0.6, seed 7), shake@250 → 3 kimlik, startMs 3200/3200/3450.
  7. Batch atomikliği: [addEffect geçerli, addEffect geçersiz] → hiçbiri eklenmedi, Code BATCH_FAILED değil kendi kodu, Path "batch[1]...".
     Geçerli 3 komutluk batch → tek Undo hepsini geri alır.
  8. Undo/Redo: 5 farklı komut → 5 Undo → belge boş belgeyle aynı JSON; 5 Redo → son hâlle aynı JSON. Undo sonrası yeni komut redo'yu siler.
  9. Birleştirme: setParam fx_1 amplitude 21,22,…,40 (her biri 100 ms arayla, 20 komut) → TEK Undo amplitude'u eski değere döndürür.
     Arada 1500 ms bekleme → iki ayrı adım. Farklı param adı → ayrı adım.
  10. Geçmiş sınırı: 250 komut → CanUndo 200 kez true, 201.'de false.
  11. moveItem: zincir sırası değişti; DescribeProject sırası da değişti.
  12. DescribeProject: (4)+(6)'daki belge için çıktı, SABİT beklenen metinle birebir aynı (beklenen metni sandbox içinde yaz).
  13. Kimlikler: fx_1, fx_2, fx_3 ekle; fx_3'ü sil; yeni efekt → fx_4 (fx_3 yeniden VERİLMEZ). Kaydet-aç sonrası yeni efekt → fx_5.
      Elle düzenlenmiş JSON'da idCounters.fx = 1 ama fx_7 var → Parse sayacı 7'ye yükseltir, yeni efekt fx_8.
  14. Kayıt: Save → Load → JSON aynı. Var olan dosyaya Save → .bak oluştu. Kayıt sırasında doğrulama hatası simüle et (bozuk belge) → hedef dosya
      ESKİ hâlinde, .tmp yok.
  15. Snapshot: Snapshot alındıktan sonra session'a komut → snapshot DEĞİŞMEDİ.
  16. "LLM senaryosu": aşağıdaki JSON metni Execute(string) ile tek seferde → Ok; DescribeProject beklenen metin:
      [{"command":"setMedia","args":{"path":"demo.mp4","fps":"30/1","durationMs":10000,"width":1280,"height":720}},
       {"command":"addMarker","args":{"atMs":2000,"label":"vuruş"}},
       {"command":"placePack","args":{"atMs":2000,"items":[{"effect":"shake","offsetMs":0,"params":{"amplitude":24},"seed":11},
                                                          {"effect":"flash","offsetMs":0,"seed":12}]}}]
  17. Katalog: EffectCatalog.ToJson(BuiltInEffectSource) 3 efekt, her birinde params ve description.
  18. Tüm CommandResult'lar ToJson ile serileşiyor (bir örneği konsola bas).

## DOKUNMA
- MyProject.Effects, MyProject.Video, Entities, Helpers, DAL, BLL, UI, docs, CLAUDE.md, check.ps1 — DEĞİŞTİRME
  (Effects/Video'da eksik/hatalı bir şey bulursan raporda yaz, kendin düzeltme)
- C:\Proje\_PLANLAMA içinde yalnızca bu dosyanın (GOREVLER\G06_engine_cekirdek.md) "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Hedef değerler
- Yukarıdaki 18 kontrol; DescribeProject metinleri BİREBİR.
- Execute + undo görüntüsü 50 öğeli belgede komut başına < 5 ms (ölç, raporla; paralel görev varsa yanıltıcı olabilir, belirt).

## Bitti sayılır
- [ ] powershell -NoProfile -ExecutionPolicy Bypass -File C:\Proje\check.ps1 → derleme 0 hata, EngineSandbox GEÇTİ, çıkış 0
- [ ] EngineSandbox "TÜM KONTROLLER GEÇTİ"
- [ ] Yeni projeler iki çözüm dosyasında; `dotnet sln list` başka görevlerin projelerini de gösteriyor
- [ ] Engine hiçbir WinForms, System.Data/SqlClient ya da SkiaSharp tipi kullanmıyor (grep ile kontrol et, raporla)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: eklenen dosyalar, "Bitti sayılır" ✅/❌, EngineSandbox çıktısının tamamı,
CommandRegistry.ToJson() çıktısı (tam), derleme özeti, `git status --short`, sorunlar/tahminler, ve öğrenciye 4–6 cümle "Ne öğrendik?"
(komut deseni nedir, neden görüntü tabanlı geri al, birleştirme neden gerekli, neden atomik kayıt, makinece okunur hata neden LLM için önemli).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: iş mantığı tek yerde mi (komutlar şemadan doğrulanıyor mu, her komutta elle tekrar var mı); birleştirme saat enjeksiyonu;
  batch atomikliği (yarım uygulanmış belge kalıyor mu); kimlik kuralı; `TimeMap` tamsayı aritmetiği; JSON kararlılığı.
- G18 (Renderer + vfxcli) bunun üstüne yazılacak: `Snapshot()` → EffectChain kurulumu; `CommandRegistry.ToJson()` → `vfxcli commands`.
- G05 notları (TryParse, rasyonel fps, PeekPixels) G18'de render tarafında uygulanacak.

---

## WORKER RAPORU
### Eklenen dosyalar
- `MyProject.Engine\MyProject.Engine.csproj` (net48, Newtonsoft.Json 13.0.3, Effects + Video ProjectReference)
- `MyProject.Engine\ProjectDocument.cs`, `ProjectDocument.Json.cs` (model + ToJson/Parse), `ProjectMigrations.cs`, `EngineError.cs`, `TimeMap.cs`, `Suggest.cs` (Levenshtein + invariant sayı biçimleri), `IEffectSource.cs` (BuiltIn/User/Composite + EffectCatalog), `EditorSession.cs`, `ProjectDescriber.cs`, `ProjectFile.cs`
- `MyProject.Engine\Commands\CommandInfo.cs` (CommandInfo, CommandResult, DocumentChangedEventArgs), `ArgsValidator.cs` (şema kurucu `S` + şemadan genel doğrulama), `CommandContext.cs`, `CommandRegistry.cs`, `EffectCommands.cs` (9 komutun gövdesi)
- `tools\EngineSandbox\EngineSandbox.csproj`, `Program.cs`
- `MyProject.sln` ve `MyProject.slnx`: yalnız Engine + EngineSandbox eklendi; öteki worker'ların projeleri listede duruyor (BLL, DAL, LibrarySandbox, VideoSandbox…). Ekleme öncesi/sonrası `dotnet sln list` kontrol edildi.

### Bitti sayılır
- ✅ `check.ps1` → derleme 0 hata / 0 uyarı, 4 sandbox (Effects, Engine, Library, Video) GEÇTİ, çıkış 0. (Öteki görevlerin dosyaları diskte vardı ama hepsi geçti; yarım sandbox sorunu yaşanmadı.)
- ✅ EngineSandbox "TÜM KONTROLLER GEÇTİ (111)": istenen 18 kontrolün hepsi + ek kontroller + başarım
- ✅ Yeni projeler iki çözümde; `dotnet sln list` diğer görevlerin projelerini de gösteriyor
- ✅ `grep -rnE "System.Windows.Forms|System.Data|SqlClient|SkiaSharp" MyProject.Engine --include=*.cs` → eşleşme yok. `Random` yalnız `EditorSession`'da kimlik tohumu için kullanılıyor (görev bunu serbest bırakıyor, render yolu değil).
- Başarım (50 öğeli belge): Execute ≈ 0,7 ms/komut, Undo ≈ 0,7 ms/adım (hedef < 5 ms). Ölçüm G03/G17 aynı anda çalışırken yapılmış olabilir, yaklaşık değerdir.

### Tasarım notları / kararlar (görev metninin boşluklarını doldurduklarım)
- Komut yürütme "doğrula → çalışma kopyasında uygula → başarılıysa yerine koy": hata olursa belge hiç dokunulmamış kalır (batch atomikliği bedava). Çalışma kopyası = geçmişe zaten konan JSON'dan Parse (komut başına bir ToJson + bir Parse).
- `Document` nesnesi Undo/Redo ve her başarılı komutta YENİ nesne olur; referans saklanmamalı (sınıf yorumunda yazılı).
- Birleştirme penceresi son komutun zamanına göre kayar (100 ms arayla 20 komut tek adım). `BATCH_FAILED` yalnız boş batch için; batch içi hatalar kendi kodunu taşır.
- Batch ilk hatada durur (sonraki komut öncekinin kimliğine bağlı olabilir). Hata Path'i `batch[i].args.…`; placePack öğesinde `args.items[i].…`.
- Parametre sayıları belgeye tamsayıysa `20`, değilse `0.85` yazılır (`20.0` değil); renkler büyük harfe normalleşir. Boş `label` null olur.
- `setMedia` fps'i normalleştirir ("30" → "30/1"); medya kısalınca dışarıda kalan efektler için UYARI verir (hata değil).
- Parse bilinmeyen üst düzey alanı uyarı olarak bildirir. `ProjectFile.Save` hata durumunda `ProjectFileException` (Errors listeli) fırlatır.
- Effects/Video'da eksik/hatalı bir şey bulmadım; dokunmadım.

### Bilinen sınırlar
- Kullanıcı efekti kaynaktan silinirse belgedeki öğe kalır; `setParam` o öğede UNKNOWN_EFFECT verir, DescribeProject parametreleri belge sırasıyla yazar.
- M1'de tek iz varsayımı: komutlar ilk "effects" izini (`EffectsTrack`) kullanır.

### CommandRegistry.ToJson() çıktısı (tam)
```json
[
  {
    "name": "setMedia",
    "description": "Üzerinde çalışılan videoyu ve proje kare hızını ayarlar. Kare hızı kesir olarak verilir (\"30/1\", \"30000/1001\").",
    "argsSchema": {
      "type": "object",
      "properties": {
        "path": {
          "type": "string",
          "description": "Video dosyasının yolu."
        },
        "fps": {
          "type": "string",
          "description": "Kare hızı, kesir olarak: \"30/1\", \"30000/1001\" (29.97)."
        },
        "durationMs": {
          "type": "integer",
          "minimum": 1,
          "description": "Video süresi, milisaniye."
        },
        "width": {
          "type": "integer",
          "minimum": 2,
          "description": "Görüntü genişliği, piksel (döndürme uygulanmış)."
        },
        "height": {
          "type": "integer",
          "minimum": 2,
          "description": "Görüntü yüksekliği, piksel (döndürme uygulanmış)."
        }
      },
      "required": [
        "path",
        "fps",
        "durationMs",
        "width",
        "height"
      ],
      "additionalProperties": false
    }
  },
  {
    "name": "addEffect",
    "description": "Efekt zincirine bir efekt ekler. Eksik parametreler ve zarf efektin varsayılanından doldurulur. Yeni öğenin kimliği (fx_N) sonuçta döner.",
    "argsSchema": {
      "type": "object",
      "properties": {
        "effect": {
          "type": "string",
          "description": "Efekt kodu, ör. \"shake\" (kullanıcının efektleri \"user/<kod>\")."
        },
        "startMs": {
          "type": "integer",
          "minimum": 0,
          "description": "Efektin başladığı an, milisaniye (medya varsa süreden küçük olmalı)."
        },
        "params": {
          "type": "object",
          "description": "Parametre adı → değer (sayı ya da \"#RRGGBB\"). Efektin tanımındaki adlar ve aralıklar geçerlidir; verilmeyenler varsayılan olur."
        },
        "envelope": {
          "type": "object",
          "properties": {
            "attackMs": {
              "type": "integer",
              "minimum": 0,
              "maximum": 60000,
              "description": "Yükseliş süresi (ms)."
            },
            "holdMs": {
              "type": "integer",
              "minimum": 0,
              "maximum": 60000,
              "description": "Tepede tutma süresi (ms)."
            },
            "decayMs": {
              "type": "integer",
              "minimum": 0,
              "maximum": 60000,
              "description": "Sönüm süresi (ms)."
            },
            "curve": {
              "type": "string",
              "enum": [
                "exp",
                "linear",
                "smooth",
                "bounce"
              ],
              "description": "Sönüm eğrisi."
            }
          },
          "additionalProperties": false,
          "description": "Zarf; verilmeyen alanlar efektin varsayılanından gelir. attack+hold+decay toplamı 1..60000 ms olmalı."
        },
        "intensity": {
          "type": "number",
          "minimum": 0.0,
          "maximum": 4.0,
          "description": "Genel şiddet çarpanı, 0..4 (varsayılan 1)."
        },
        "mix": {
          "type": "number",
          "minimum": 0.0,
          "maximum": 1.0,
          "description": "Orijinalle karışım, 0..1 (1 = tam efekt)."
        },
        "seed": {
          "type": "integer",
          "minimum": 1,
          "maximum": 16777215,
          "description": "Rastgelelik tohumu, 1..16777215 (verilmezse üretilir ve belgeye yazılır)."
        },
        "label": {
          "type": "string",
          "description": "İsteğe bağlı kısa ad."
        },
        "index": {
          "type": "integer",
          "minimum": 0,
          "description": "Zincirdeki yer, 0 tabanlı (verilmezse sona eklenir)."
        }
      },
      "required": [
        "effect",
        "startMs"
      ],
      "additionalProperties": false
    }
  },
  {
    "name": "removeItem",
    "description": "Efekt öğesini siler. Kimliği bir daha kullanılmaz.",
    "argsSchema": {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "Efekt öğesinin kimliği, ör. \"fx_3\"."
        }
      },
      "required": [
        "id"
      ],
      "additionalProperties": false
    }
  },
  {
    "name": "setParam",
    "description": "Bir efekt öğesinin tek bir parametresini değiştirir (kaydırıcı sürükleme). Sayı parametresi min..max aralığında olmalı; renk \"#RRGGBB\" olmalı.",
    "argsSchema": {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "Efekt öğesinin kimliği, ör. \"fx_1\"."
        },
        "name": {
          "type": "string",
          "description": "Parametre adı, ör. \"amplitude\"."
        },
        "value": {
          "description": "Yeni değer: sayı ya da \"#RRGGBB\" renk metni."
        }
      },
      "required": [
        "id",
        "name",
        "value"
      ],
      "additionalProperties": false
    }
  },
  {
    "name": "setItem",
    "description": "Efekt öğesinin ortak alanlarını değiştirir: başlangıç zamanı, şiddet, karışım, tohum, etiket, zarf. Verilmeyen alanlar değişmez; en az bir alan verilmeli.",
    "argsSchema": {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "Efekt öğesinin kimliği."
        },
        "startMs": {
          "type": "integer",
          "minimum": 0,
          "description": "Yeni başlangıç anı, ms."
        },
        "envelope": {
          "type": "object",
          "properties": {
            "attackMs": {
              "type": "integer",
              "minimum": 0,
              "maximum": 60000,
              "description": "Yükseliş süresi (ms)."
            },
            "holdMs": {
              "type": "integer",
              "minimum": 0,
              "maximum": 60000,
              "description": "Tepede tutma süresi (ms)."
            },
            "decayMs": {
              "type": "integer",
              "minimum": 0,
              "maximum": 60000,
              "description": "Sönüm süresi (ms)."
            },
            "curve": {
              "type": "string",
              "enum": [
                "exp",
                "linear",
                "smooth",
                "bounce"
              ],
              "description": "Sönüm eğrisi."
            }
          },
          "additionalProperties": false,
          "description": "Zarf; verilmeyen alanlar efektin varsayılanından gelir. attack+hold+decay toplamı 1..60000 ms olmalı."
        },
        "intensity": {
          "type": "number",
          "minimum": 0.0,
          "maximum": 4.0,
          "description": "Genel şiddet çarpanı, 0..4."
        },
        "mix": {
          "type": "number",
          "minimum": 0.0,
          "maximum": 1.0,
          "description": "Orijinalle karışım, 0..1."
        },
        "seed": {
          "type": "integer",
          "minimum": 1,
          "maximum": 16777215,
          "description": "Rastgelelik tohumu, 1..16777215."
        },
        "label": {
          "type": "string",
          "description": "Kısa ad (boş metin = adı kaldır)."
        }
      },
      "required": [
        "id"
      ],
      "additionalProperties": false
    }
  },
  {
    "name": "moveItem",
    "description": "Efekti zincirde başka sıraya taşır. Sıra efekt zincirinin uygulanma sırasıdır (önce bükme sonra renk ≠ tersi).",
    "argsSchema": {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "Efekt öğesinin kimliği."
        },
        "toIndex": {
          "type": "integer",
          "minimum": 0,
          "description": "Yeni sıra, 0 tabanlı (0 = zincirin başı)."
        }
      },
      "required": [
        "id",
        "toIndex"
      ],
      "additionalProperties": false
    }
  },
  {
    "name": "placePack",
    "description": "Bir efekt paketini zamana yerleştirir: her öğe atMs + offsetMs anına eklenir. Hepsi ya da hiçbiri eklenir; kimlikler sırayla döner.",
    "argsSchema": {
      "type": "object",
      "properties": {
        "atMs": {
          "type": "integer",
          "minimum": 0,
          "description": "Paketin yerleştirildiği an, milisaniye."
        },
        "sourcePackId": {
          "type": "integer",
          "minimum": 0,
          "description": "Paketin kitaplıktaki numarası (bilgi amaçlı, isteğe bağlı)."
        },
        "items": {
          "type": "array",
          "items": {
            "type": "object",
            "properties": {
              "effect": {
                "type": "string",
                "description": "Efekt kodu."
              },
              "offsetMs": {
                "type": "integer",
                "minimum": 0,
                "description": "Paketin başlangıcına göre kayma, ms."
              },
              "params": {
                "type": "object",
                "description": "Parametre adı → değer (sayı ya da \"#RRGGBB\"). Efektin tanımındaki adlar ve aralıklar geçerlidir; verilmeyenler varsayılan olur."
              },
              "envelope": {
                "type": "object",
                "properties": {
                  "attackMs": {
                    "type": "integer",
                    "minimum": 0,
                    "maximum": 60000,
                    "description": "Yükseliş süresi (ms)."
                  },
                  "holdMs": {
                    "type": "integer",
                    "minimum": 0,
                    "maximum": 60000,
                    "description": "Tepede tutma süresi (ms)."
                  },
                  "decayMs": {
                    "type": "integer",
                    "minimum": 0,
                    "maximum": 60000,
                    "description": "Sönüm süresi (ms)."
                  },
                  "curve": {
                    "type": "string",
                    "enum": [
                      "exp",
                      "linear",
                      "smooth",
                      "bounce"
                    ],
                    "description": "Sönüm eğrisi."
                  }
                },
                "additionalProperties": false,
                "description": "Zarf; verilmeyen alanlar efektin varsayılanından gelir. attack+hold+decay toplamı 1..60000 ms olmalı."
              },
              "intensity": {
                "type": "number",
                "minimum": 0.0,
                "maximum": 4.0,
                "description": "Genel şiddet çarpanı, 0..4 (varsayılan 1)."
              },
              "mix": {
                "type": "number",
                "minimum": 0.0,
                "maximum": 1.0,
                "description": "Orijinalle karışım, 0..1 (1 = tam efekt)."
              },
              "seed": {
                "type": "integer",
                "minimum": 1,
                "maximum": 16777215,
                "description": "Rastgelelik tohumu, 1..16777215 (verilmezse üretilir ve belgeye yazılır)."
              },
              "label": {
                "type": "string",
                "description": "İsteğe bağlı kısa ad."
              }
            },
            "required": [
              "effect",
              "offsetMs"
            ],
            "additionalProperties": false
          },
          "minItems": 1,
          "description": "Pakettaki efektler."
        }
      },
      "required": [
        "atMs",
        "items"
      ],
      "additionalProperties": false
    }
  },
  {
    "name": "addMarker",
    "description": "Zaman çizgisine bir işaret (ör. müzikte vuruş anı) ekler. Kimliği (mk_N) sonuçta döner.",
    "argsSchema": {
      "type": "object",
      "properties": {
        "atMs": {
          "type": "integer",
          "minimum": 0,
          "description": "İşaretin anı, milisaniye."
        },
        "label": {
          "type": "string",
          "description": "İsteğe bağlı kısa ad."
        }
      },
      "required": [
        "atMs"
      ],
      "additionalProperties": false
    }
  },
  {
    "name": "removeMarker",
    "description": "İşareti siler.",
    "argsSchema": {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "İşaret kimliği, ör. \"mk_1\"."
        }
      },
      "required": [
        "id"
      ],
      "additionalProperties": false
    }
  }
]
```

### EngineSandbox çıktısı (tam)
```
== 1) TimeMap
GEÇTİ  30/1: 1000 ms → 30
GEÇTİ  30/1: 33 ms → 1
GEÇTİ  30/1: 16 ms → 0
GEÇTİ  30/1: 17 ms → 1
GEÇTİ  30000/1001: 1001000 ms → 30000 (tam)
GEÇTİ  30000/1001: MsOfFrame(30000) = 1001000
GEÇTİ  SecondsOfMs(1500) = 1.5

== 2) Belge JSON gidiş-dönüş ve sürüm
GEÇTİ  boş belge Parse başarılı
GEÇTİ  ToJson → Parse → ToJson bayt bayt aynı
GEÇTİ  boş belgede schemaVersion 1 ve tek trk_1
{
  "schemaVersion": 1,
  "fps": "30/1",
  "media": null,
  "tracks": [
    {
      "id": "trk_1",
      "kind": "effects",
      "items": []
    }
  ],
  "markers": [],
  "idCounters": {
    "fx": 0,
    "mk": 0
  }
}
GEÇTİ  schemaVersion yok → SCHEMA_VERSION
GEÇTİ  schemaVersion 2 → SCHEMA_VERSION (v2 / v1 mesajı)
GEÇTİ  bozuk JSON → INVALID_JSON (konumlu)
GEÇTİ  bilinmeyen iz türü → INVALID_VALUE
GEÇTİ  kimlik çakışması → hata
GEÇTİ  negatif zaman → OUT_OF_RANGE
GEÇTİ  Migrations adımı listesi boş (şimdilik)

== 3) Komut listesi
(CommandRegistry.ToJson() çıktısı aşağıdaki ayrı bölümde)
GEÇTİ  9 komut
GEÇTİ  her birinin description ve argsSchema'sı dolu
GEÇTİ  addEffect required = [effect, startMs]
GEÇTİ  addEffect additionalProperties=false
GEÇTİ  beklenen 9 ad

== 4) setMedia + addEffect varsayılanları
GEÇTİ  setMedia Ok, fps normalleşti (30/1)
GEÇTİ  addEffect Ok, CreatedIds [fx_1]
GEÇTİ  amplitude=20
GEÇTİ  eksik frequency varsayılanla dolduruldu (14)
GEÇTİ  zarf efektten kopyalandı (40/0/300/exp)
GEÇTİ  seed 1..16777215 arasında
GEÇTİ  revision 2 (setMedia + addEffect)

== 5) Hatalar (kod + ipucu)
GEÇTİ  UNKNOWN_EFFECT 'shak' → öneri 'shake'
GEÇTİ  UNKNOWN_EFFECT öneri yoksa tüm kodlar listelenir
GEÇTİ  UNKNOWN_PARAM 'amplitud' → 'amplitude'
GEÇTİ  OUT_OF_RANGE amplitude 120 (ipucu 0..80)
GEÇTİ  UNKNOWN_ARG 'strtMs' → 'startMs'
GEÇTİ  MISSING_ARG startMs
GEÇTİ  BAD_TYPE startMs 'abc'
GEÇTİ  INVALID_COLOR 'kırmızı'
GEÇTİ  NOT_FOUND removeItem fx_99
GEÇTİ  UNKNOWN_COMMAND 'addEfect' → 'addEffect'
GEÇTİ  OUT_OF_RANGE startMs 99999 (medya 12400)
GEÇTİ  OUT_OF_RANGE intensity 5 (0..4)
GEÇTİ  INVALID_VALUE curve 'zigzag'
GEÇTİ  OUT_OF_RANGE zarf toplamı 0
GEÇTİ  setParam sayı yerine metin → BAD_TYPE
GEÇTİ  setItem alansız → MISSING_ARG
GEÇTİ  moveItem aralık dışı → OUT_OF_RANGE
GEÇTİ  Execute(bozuk JSON) → INVALID_JSON, revision aynı
Örnek hata sonucu:
{
  "ok": false,
  "revision": 2,
  "createdIds": [],
  "warnings": [],
  "errors": [
    {
      "code": "MISSING_ARG",
      "message": "Zorunlu 'startMs' argümanı eksik.",
      "hint": "'startMs' ekleyin (tür: tamsayı). Açıklama: Efektin başladığı an, milisaniye (medya varsa süreden küçük olmalı).",
      "path": "args.startMs"
    },
    {
      "code": "UNKNOWN_ARG",
      "message": "Bilinmeyen argüman: 'strtMs'.",
      "hint": "bunu mu demek istediniz: 'startMs'?",
      "path": "args.strtMs"
    }
  ]
}

== 6) placePack
GEÇTİ  3 kimlik sırayla
GEÇTİ  startMs 3200/3200/3450
GEÇTİ  flash: renk, şiddet, seed
GEÇTİ  sourcePackId her öğede 9
GEÇTİ  paket içinde hata → hiçbiri eklenmedi

== 7) Batch atomikliği
GEÇTİ  hatalı batch: hiçbiri eklenmedi, revision aynı
GEÇTİ  kendi kodu (BATCH_FAILED değil) ve Path batch[1]...
GEÇTİ  batch içinde UNKNOWN_COMMAND, Path batch[0].command
GEÇTİ  geçerli 3 komutluk batch Ok (sonraki komut öncekinin kimliğini kullanabilir)
GEÇTİ  batch revision +1
GEÇTİ  tek Undo hepsini geri aldı

== 8) Undo/Redo
GEÇTİ  5 Undo
GEÇTİ  5 Undo sonrası belge boş belgeyle aynı
GEÇTİ  Undo çağrısı geçmiş bitince false
GEÇTİ  5 Redo → son hâl aynı JSON
GEÇTİ  Undo sonrası CanRedo
GEÇTİ  yeni komut redo geçmişini sildi
GEÇTİ  Changed olayı (undo, redo) ve revision artışı

== 9) Birleştirme
GEÇTİ  20 setParam sonrası amplitude 40
GEÇTİ  TEK Undo amplitude'u eski değere (20) döndürdü
GEÇTİ  addEffect adımı hâlâ duruyor
GEÇTİ  1500 ms ara → iki ayrı adım (Undo 50'ye döndü)
GEÇTİ  farklı param adı → ayrı adım (amplitude 51'e döndü, frequency 20 kaldı)
GEÇTİ  batch birleştirmeyi kesti
GEÇTİ  batch tek adım; öncesindeki iki setItem birleşik
GEÇTİ  birleşik setItem'ler tek Undo ile 100'e döndü

== 10) Geçmiş sınırı
GEÇTİ  250 komut → 200 kez Undo mümkün, 201. değil
GEÇTİ  en eski 50 adım düştü: 50 işaret kaldı

== 11) moveItem
GEÇTİ  addEffect index:0 başa ekledi (fx_3,fx_1,fx_2)
GEÇTİ  moveItem sonrası sıra fx_1,fx_2,fx_3
GEÇTİ  DescribeProject sırası da değişti

== 12) DescribeProject
Proje · v1 · 30/1 fps · medya: klip.mp4 (12.400 sn, 1920x1080)
Efekt zinciri (2):
  1. fx_1 shake      3.200–3.540 sn  amplitude=20 frequency=14  int=1 mix=1 seed=48211
  2. fx_2 flash      3.200–3.483 sn  strength=0.85 color=#FFE0A0  int=0.6 mix=1 seed=7
İşaretler (1):
  mk_1 3.200 sn "vuruş"
GEÇTİ  çıktı beklenen metinle BİREBİR aynı
GEÇTİ  boş proje: medya yok / Efekt zinciri (0): —

== 13) Kimlikler asla yeniden kullanılmaz
GEÇTİ  fx_3 silindi; yeni efekt fx_4 (fx_3 verilmedi)
GEÇTİ  kaydet-aç sonrası yeni efekt fx_5
GEÇTİ  Undo sayacı da geri aldı (yeniden fx_5)
GEÇTİ  elle düzenlenmiş JSON: sayaç 7'ye yükseltildi
GEÇTİ  yeni efekt fx_8

== 14) Atomik kayıt
GEÇTİ  Save → Load → JSON aynı
GEÇTİ  dosya BOM'suz UTF-8
GEÇTİ  ilk kayıtta .tmp ve .bak yok
GEÇTİ  var olan dosyaya Save → .bak oluştu
GEÇTİ  .bak eski hâli tutuyor (1 işaret), dosya yeni (2 işaret)
GEÇTİ  bozuk belge Save'de hata verdi
GEÇTİ  hedef dosya ESKİ hâlinde
GEÇTİ  .tmp silindi
GEÇTİ  olmayan dosya Load → NOT_FOUND

== 15) Snapshot
GEÇTİ  session değişti
GEÇTİ  snapshot DEĞİŞMEDİ
GEÇTİ  snapshot ayrı nesne

== 16) LLM senaryosu (tek seferde JSON)
GEÇTİ  Execute(string) Ok
GEÇTİ  CreatedIds mk_1, fx_1, fx_2
Proje · v1 · 30/1 fps · medya: demo.mp4 (10.000 sn, 1280x720)
Efekt zinciri (2):
  1. fx_1 shake      2.000–2.340 sn  amplitude=24 frequency=14  int=1 mix=1 seed=11
  2. fx_2 flash      2.000–2.283 sn  strength=0.85 color=#FFF2C0  int=1 mix=1 seed=12
İşaretler (1):
  mk_1 2.000 sn "vuruş"
GEÇTİ  DescribeProject beklenen metinle birebir
GEÇTİ  tek komut nesnesi de çalışır
GEÇTİ  'command' eksik → MISSING_ARG

== 17) Efekt kataloğu
GEÇTİ  3 efekt
GEÇTİ  her birinde params ve description
GEÇTİ  kodlar shake, flash, rgbsplit
GEÇTİ  Composite: Resolve ve Codes

== 18) CommandResult.ToJson
GEÇTİ  başarılı sonuç serileşti
GEÇTİ  hatalı sonuç serileşti (code/message/hint/path)
{
  "ok": false,
  "revision": 1,
  "createdIds": [],
  "warnings": [],
  "errors": [
    {
      "code": "OUT_OF_RANGE",
      "message": "'startMs' en az 0 olmalı, verilen -1.",
      "hint": "geçerli aralık en az 0",
      "path": "args.startMs"
    }
  ]
}

== Başarım: 50 öğeli belgede komut başına süre
Execute: 0.68 ms/komut; Undo: 0.65 ms/adım (hedef < 5 ms)
GEÇTİ  Execute < 5 ms/komut
GEÇTİ  Undo < 5 ms/adım

TÜM KONTROLLER GEÇTİ (110)
```

### git status --short
Bu görevin dosyaları: `MyProject.Engine/`, `tools/EngineSandbox/`, `MyProject.sln`, `MyProject.slnx` (sln/slnx'te G03/G17'nin eklemeleri de var). Çalışma ağacındaki diğer değişiklikler (BLL, DAL, Video, LibrarySandbox, planlama dosyaları) öteki görevlerindir; dokunmadım.
```
M MyProject.BLL/MyProject.BLL.csproj
 M MyProject.UI/MyProject.UI.csproj
 M MyProject.UI/Program.cs
 M MyProject.Video/FrameReader.cs
 M MyProject.Video/FrameWriter.cs
 M MyProject.Video/MyProject.Video.csproj
 M MyProject.sln
 M MyProject.slnx
 M _PLANLAMA/GOREVLER/G03_efekt_kutuphanesi_bll.md
 M _PLANLAMA/GOREVLER/G17_calisma_kopyasi.md
 M _PLANLAMA/SESSION_LOG.md
 M _PLANLAMA/YOL_HARITASI.md
 M tools/VideoSandbox/Program.cs
?? MyProject.BLL/EffectLibraryService.cs
?? MyProject.BLL/EffectPresetService.cs
?? MyProject.BLL/LibraryHelper.cs
?? MyProject.BLL/PackService.cs
?? MyProject.DAL/EffectDefinitionRepository.cs
?? MyProject.DAL/EffectPresetRepository.cs
?? MyProject.DAL/PackRepository.cs
?? MyProject.DAL/SqlLike.cs
?? MyProject.Engine/
?? MyProject.Video/FfmpegCapabilities.cs
?? MyProject.Video/ImportPlan.cs
?? MyProject.Video/MediaImporter.cs
?? tools/EngineSandbox/
?? tools/LibrarySandbox/
?? tools/VideoSandbox/Program.Import.cs
```

### Ne öğrendik?
**Komut deseni:** kullanıcının her eylemi adlı bir komut + JSON argümandır; form, komut satırı ve yapay zekâ aynı kapıdan girer, iş mantığı tek yerde kalır ve komutlar kendilerini şemayla tanıtır. **Görüntü tabanlı geri al:** her komuttan önce belgenin kopyasını saklamak, her komut için "tersini yapan" kod yazmaktan çok daha az hata çıkarır; yeni komut eklemek geri alma kodu gerektirmez. **Birleştirme:** kaydırıcı sürüklerken saniyede onlarca komut gelir; hepsi ayrı adım olsa geri al tuşu işe yaramazdı, bu yüzden art arda aynı alanı değiştiren komutlar tek adım olur (saat dışarıdan verildiği için bu test edilebilir). **Atomik kayıt:** önce yan dosyaya yazıp geri okuyarak doğrulamak, sonra yer değiştirmek, kayıt sırasında elektrik kesilse bile ya eski ya yeni dosyanın sağlam kalmasını sağlar. **Makinece okunur hata:** sabit kod + "bunu mu demek istediniz" ipucu + hata yolu, bir yapay zekânın hatasını kendi başına düzeltmesine imkân verir; sessizce düzeltmek neyin yanlış olduğunu gizlerdi.


---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- `check.ps1` BM tarafından yeniden çalıştırıldı (üç görev birlikte, boş makine): derleme 0 hata, 4 sandbox GEÇTİ, çıkış 0. EngineSandbox 110 kontrol.
- Kod: komutlar şemadan genel doğrulanıyor (`ArgsValidator`), yürütme "çalışma kopyasında uygula → başarılıysa yerine koy" → batch atomikliği yapısal.
  Saat enjeksiyonu (`Func<DateTime>`) var; `TimeMap.FrameAtMs` tamamen tamsayı (floor bölme). `Random` yalnız tohum üretiminde (tohum belgeye yazılır → belirlenimli).
- Uçtan uca (BM, scratch konsol): G03 `GetPackPlacementJson` + `atMs: 3200` → `placePack` Ok, 4 kimlik, `user/<kod>` efekti `UserEffectSource` ile çözüldü,
  startMs/şiddet/mix/seed/sourcePackId doğru; DescribeProject doğru.
- Küçük notlar (G18'de düzelt): şema açıklamasında "Pakettaki" → "Paketteki"; DescribeProject'te uzun efekt kodu (`user/...`) sütunu kaydırıyor;
  `MsOfFrame` double döndürüyor (render tarafında kare dizini esas alınmalı). Birleştirme penceresi kayan (son komuta göre) — kabul.
