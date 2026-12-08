# G77 · Müzik yapısı (giriş / yükseliş / drop / bölümler) + kesmeleri vuruşa hizala (Dalga T2a)

| Alan | Değer |
|---|---|
| Faz / Gün | Dalga T2a (elle edit yardımcıları, motor), 2026-12-08 |
| Bağımlılık | T1 (G74 + G75) commit'li |
| Tahmini boyut | orta |
| Durum | ✅ worker bitti (BM incelemesi bekliyor) |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Önce oku
1. C:\Proje\_PLANLAMA\GOREVLER\_DALGA_T2a_ORTAK.txt (ortak kurallar + BAĞLAM KURALI + dosya sahipliği). Senin satırın: "G77".
2. C:\Proje\CLAUDE.md. docs\ANALIZ.md (vuruş, sessizlik, LUFS, düzey zarfları `levels`).
3. MyProject.Video\Analysis\AudioAnalyzer.cs (Grep -n "Levels\|Version\|Analyze(" + bölge bölge), AnalysisTypes.cs (tamamı), MyProject.Engine\Analysis\MediaAnalysis.cs (tamamı), AnalysisCache.cs (yalnız yazma/okuma bölümü).
4. tools\Shared\SynthMusic.cs (8 senaryo; `drop_150` sessiz giriş + riser + drop) ve tools\VideoSandbox\Program.G73.cs (puanlama kalıbı: doğru listeye karşı ölçme).
5. IntentCommands.cs'te `alignToBeats` (Grep -n "alignToBeats") — yeni komut aynı kalıpla (vuruşları önbellekten okur, uyarı biçimi, tek geri al).
Aynı anda G76 (SFX, Engine\Audio\Sfx + Commands) çalışıyor; onun dosyalarına dokunma.

## Görev — neden
Edit yapan kişi müziğin yapısına göre keser: sakin girişte yavaş planlar, yükselişte hızlanan kesmeler, drop'ta en güçlü an + darbe.
Bugün editör yalnız vuruşları biliyor. (A) müziğin bölümlerini ve drop'larını buluyoruz ve işaret olarak gösterilebilir hale getiriyoruz;
(B) kullanıcının elle yaptığı kesmeleri tek komutla en yakın vuruşa oturtuyoruz (dış LLM ölçümü: TikTok edit'lerinde kesmelerin %75–95'i bir müzik olayına 80 ms içinde oturuyor).

## A. Müzik yapısı — YENİ MyProject.Video\Analysis\MusicStructure.cs (saf C#, belirlenimli)
- Girdi: mevcut analizin düzey zarfları (`levels`: full/bass/mid/high, 10 ms) + vuruşlar/BPM + onset'ler. Ses yeniden çözülmez.
- Çıktı: `sections: [{startMs, endMs, kind, energy}]` (kind: intro, build, drop, break, outro, verse — en az intro/build/drop/break) ve `drops: [{atMs, strength}]`.
  Yöntem önerisi: ölçü (4 vuruş) başına enerji + bas oranı + onset yoğunluğu → yenilik (novelty) eğrisi → sınırlar ölçü başına oturtulur; drop = uzun yükselişten / sessizlikten sonra
  enerji ve bas'ın ani sıçradığı ölçü başı. Yorumlarda "grafikte ne arıyoruz" anlat.
- AudioAnalyzer sonucuna eklenir, MediaAnalysis/AnalysisCache yazar ve okur; `AudioAnalyzer.Version` 4 → 5 (yorum: "5: G77 — bölümler ve drop'lar").
- vfxcli: `vfxcli structure <video|proje> [--json] [--add-markers]` (işaretler: "drop", "yükseliş" … tek Batch, `setMarker`/`addMarker` kalıbıyla). Mevcut `analyze` özetine bölüm sayısı + ilk drop anı.

## B. Doğru cevap — tools\Shared\SynthMusic.cs'e EKLE
- Her senaryoya doğru bölüm listesi ve drop anları (üretici zaten biliyor: ör. drop_150 → intro 0–8000, build 8000–12000, drop 12000…). En az 3 senaryoda bölüm değişimi olmalı;
  gerekiyorsa 1–2 yeni senaryo EKLE (ör. `yapi_128`: 8 ölçü giriş → 8 ölçü yükseliş → drop → 8 ölçü kırılma → ikinci drop). Var olan senaryoların örnekleri DEĞİŞMEZ (G73 kontrolleri aynen geçmeli).

## C. Kesmeleri vuruşa hizala — niyet komutu `snapCutsToBeats {track?, ids?, maxShiftMs? (vars. 120), media?}`
- Bir video izindeki her KESME (bitişik iki klibin sınırı) en yakın vuruşa taşınır: soldaki klibin outMs'i, sağdakinin inMs + startMs'i aynı Δ ile (izde boşluk ya da bindirme oluşmaz;
  klip hızı varsa kaynak Δ = proje Δ × hız). Kaynakta yeterli malzeme (tutamak) yoksa o kesme taşınmaz + uyarı. Kesmeye bağlı geçiş kesmeyle birlikte kayar.
- maxShiftMs'ten uzak kesme yerinde kalır + uyarı; tek geri al adımı; kilitli izde TRACK_LOCKED. Vuruşlar analiz önbelleğinden (yoksa alignToBeats'teki hata ve ipucu).

## D. Kanıt
- YENİ tools\VideoSandbox\Program.G77.cs: her senaryoda bölüm sınırları doğru listeye karşı (±1 ölçü) — isabet/kaçan/uydurma tablosu; drop anı ±1 vuruş (drop_150 ve yeni senaryo zorunlu GEÇTİ);
  piyano_davulsuz ve gurultulu'da uydurma drop yok ya da düşük strength (BİLGİ + eşik). Belirlenimlilik (aynı WAV → aynı yapı). G73 kontrolleri aynen GEÇTİ.
- YENİ tools\EngineSandbox\Program.G77.cs: snapCutsToBeats — 3 kesmeli proje + bilinen vuruşlar → kesmeler vuruşta (±1 kare), izde boşluk/bindirme yok, toplam süre aynı,
  geçiş kesmeyle kaydı, tek Ctrl+Z eski hale (belge bayt bayt), tutamaksız kesme taşınmadı + uyarı, maxShiftMs dışı kaldı + uyarı; bilerek-boz: analiz yok → anlaşılır hata.
  `structure --add-markers` → işaretler doğru anlarda, tek Batch.
- Davranış korunur: VideoSandbox, EngineSandbox, McpSandbox, TimelineSandbox aynen GEÇTİ.

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata, yeni uyarı yok
- [ ] D'deki kontroller GEÇTİ; listelenen sandbox'lar aynen GEÇTİ
- [ ] docs\ANALIZ.md (bölümler/drop, yöntem + ölçülen doğruluk tablosu), VFXCLI.md (structure), PROJE_BICIMI.md gerekiyorsa
- [ ] Raporda motor↔arayüz eşleme listesi ("arayüz T2b'de": zaman çizgisinde bölüm şeridi, "Kesmeleri vuruşa hizala" düğmesi)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, maddeler ✅/❌, doğruluk tablosu, sandbox özetleri, `git status --short`,
sorunlar/tahminler, öğrenciye 3–6 cümlelik "Ne öğrendik?" (müziğin "enerji eğrisi" ve drop'un sayısal izi).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İnceleme: G73 sayıları değişmedi mi (senaryo örnekleri aynı), Version 5 önbelleği yeniliyor mu, snapCutsToBeats hızlı klipte doğru Δ mı, geçiş kayması.
- T2b: zaman çizgisinde bölüm şeridi (renkli bantlar) + drop işareti + "Kesmeleri vuruşa hizala" düğmesi.

---

## WORKER RAPORU

**Durum: tamamlandı.** `git commit` atılmadı; check.ps1 ve EditorUiSandbox KOŞULMADI.

### Değişen / yeni dosyalar (G77)
- YENİ `MyProject.Video\Analysis\MusicStructure.cs` (`MusicStructureAnalyzer`, saf C#); `AnalysisTypes.cs` (MusicSection, MusicDrop, MusicStructure; `AudioAnalysisResult.Structure`); `AudioAnalyzer.cs` (yapı çağrısı, `Version` 4 → 5).
- `MyProject.Engine\Analysis\MediaAnalysis.cs` (`audio.structure` yaz/oku; okurken İSTEĞE BAĞLI: elle kurulmuş sahte analizler bozulmasın, gerçek eski önbellek zaten sürümle elenir), `AnalysisCache.cs` (tek satır).
- YENİ `MyProject.Engine\Analysis\StructureReports.cs` (sorgu, JSON, işaret Batch'i; vfxcli ve ileride MCP ortak). **BM'den istek/bilgi:** `AnalysisReports.cs`'e (sahiplik tablosunda yok) yalnız `analyze` özetine `sectionCount` + `firstDropMs` eklendi (görevin istediği; 6 satır).
- `IntentCommands.cs` (`SnapCutsToBeats`, `PlanResize`), `CommandRegistry.Intent.cs` (kayıt).
- `tools\Shared\SynthMusic.cs` (`SynthPart`, `Parts`, `DropsMs`, `StructureScenarioNames`, yeni senaryolar `yapi_128`, `yapi_120`; mevcut 8 senaryonun örnekleri DEĞİŞMEDİ, `ScenarioNames` 8 kaldı, G73 aynen geçti).
- YENİ `tools\VideoSandbox\Program.G77.cs`, `tools\EngineSandbox\Program.G77.cs`; `Program.cs` satırları (VideoSandbox: adım + `VFX_ONLY=G77` kısayolu; EngineSandbox: `T_G77();`).
- YENİ `toolsfxcli\Program.Structure.cs` + `Program.cs` (3 satır: kullanım, komut listesi, switch).
- Belgeler: `ANALIZ.md` (yöntem + doğruluk tablosu + biçim), `VFXCLI.md`, `PROJE_BICIMI.md`. (MCP.md'ye dokunulmadı.)

### Maddeler
- ✅ A. Müzik yapısı (bölüm + drop, ölçü ızgarası, build geri yürüyüşü, yenilik eğrisi), önbellek v5, `vfxcli structure [--json] [--add-markers]`, `analyze` özeti.
- ✅ B. Doğru cevap: tüm senaryolara `Parts`/`DropsMs`; yeni `yapi_128` (giriş-yükseliş-drop-kırılma-drop, 52,5 sn) ve `yapi_120` (giriş-yükseliş-drop-çıkış, 40 sn). Bölüm değişimi olan senaryo: drop_150, yapi_128, yapi_120.
- ✅ C. `snapCutsToBeats {track?, ids?, maxShiftMs=120, media?}`. Soldaki klibin sonu + sağdakinin başı (startMs, in/out) aynı Δ; hız (kaynak Δ = Δ × hız, ±2 ms aramayla uzunluk tam), ters klip, görüntü/üretici klip; tutamaksız / hız anahtarlı / uzak / <100 ms kalacak kesme taşınmaz + uyarı; geçiş klip kimliğine bağlı kaldığı için kesmeyle kayar; kilitli izde TRACK_LOCKED; tek geri al.
- ✅ D. Kanıt: aşağıdaki sandbox sonuçları.

### Doğruluk tablosu (VideoSandbox G77; sınır ±1 ölçü, drop ±1 vuruş)
| Parça | Doğru sınır | Bulunan | İsabet | Kaçan | Uydurma | Drop doğru/bulunan/isabet |
|---|---|---|---|---|---|---|
| drop_150 | 2 | 2 | 2 | 0 | 0 | 1/1/1 (güç 0,73) |
| yapi_128 | 4 | 4 | 4 | 0 | 0 | 2/2/2 (0,79; 0,88) |
| yapi_120 | 3 | 3 | 3 | 0 | 0 | 1/1/1 (0,93) |
| 7 düz parça | 0 | 0 | – | – | 0 | 0/0/– (en güçlü 0,00) |
Build başı en fazla 1 ölçüye yakın bulunur (yapi_128: 9375 ms, doğru 7500; riser yumuşak başladığı için geç). Ayarlar bu 10 parçayla yapıldı; gerçek şarkıda doğrulanmadı.

### Sandbox özeti
- VideoSandbox (tam, G73 + G75 + G77 dahil): TÜM KONTROLLER GEÇTİ.
- EngineSandbox (tam, `T_G76` + `T_G77` dahil): TÜM KONTROLLER GEÇTİ (1786).
- McpSandbox: GEÇTİ (143). TimelineSandbox: GEÇTİ (82).
- `dotnet build MyProject.sln`: 0 hata, 5 uyarı (hepsi eski: LayerCommands, KeyColorService; G77'den yeni uyarı yok).

### Sorunlar / tahminler / dikkat
- **Kaza:** EngineSandbox'ı öteki worker'ın (G76) EngineSandbox'ı çalışırken bir kez başlattım (süreç denetimini boru hattında yaptığım için engel olmadı); paylaşılan `%TEMP%\EngineSandbox` klasörünü silip yazdım → G76'nın o koşusu yanlış KALDI verebilir; G76 sandbox'ını yeniden koşmalı. Sonraki koşular süreç boşken yapıldı.
- Boş kalan kesme (hiçbir şey taşınmadı) diğer niyet komutları gibi geçmişte BOŞ bir adım açar (EditorSession yalnız dryRun'da açmıyor); belge bayt bayt aynı.
- Vuruşlar hizalanan klibin KENDİ sesinden geliyorsa klip kayınca vuruşlar da kayar (belgede notlu): müzik ayrı ses izinde olmalı.
- MCP aracı yok (görev yalnız vfxcli istiyordu); `StructureReports` MCP için hazır.
- Klip içi keyframe/efektler `trimClip` varsayılanı gibi yerinde kalır (kaydırılmaz).

### Motor ↔ arayüz eşleme listesi (arayüz T2b'de; bu dalgada yalnız komut/vfxcli)
| Yetenek | Şimdi | T2b arayüzü |
|---|---|---|
| Müzik yapısı | `vfxcli structure <video\|proje> [--json] [--media]`; `--add-markers` (işaretler: giriş/yükseliş/drop/kırılma/çıkış); `analyze` özetinde `sectionCount`, `firstDropMs` | Zaman çizgisinde renkli bölüm şeridi + drop işareti; "Yapı işaretlerini koy" düğmesi |
| Kesmeleri vuruşa hizala | komut `snapCutsToBeats` `{track, ids[], maxShiftMs, media}` (`vfxcli apply`) | "Kesmeleri vuruşa hizala" düğmesi (▾ ♪ Vuruşlar menüsünde), maxShiftMs kaydırıcısı, uyarıları durum çubuğunda gösterme |

### Ne öğrendik? (öğrenciye)
Müziğin "enerji eğrisi" = ses düzeyini ölçü ölçü ortalayıp çizmek: sakin giriş düşük ve düz bir çizgi, yükseliş yukarı eğimli, drop ise bir ölçü başında eğrinin bir anda zıplaması. Drop'u yalnız "ses yükseldi" diye bulamayız, çünkü yükselişteki davul rulosu da sesi artırır; asıl iz bas bandında: drop'ta bas birden gelir. Bu yüzden drop puanında bası ağırlıklı tuttuk. Bölümleri bulmak için her ölçü başının solundaki iki ölçü ile sağındaki iki ölçüyü karşılaştırdık: fark büyükse orada yeni bir bölüm başlıyor ("yenilik eğrisi"). Doğru cevabı bilinen sentetik müzikle ölçmek, ayarı kulakla değil sayıyla yapmamızı sağladı: üç yapılı parçada hiç kaçan ya da uydurma sınır yok.

---

## BAŞMÜHENDİS İNCELEMESİ
_(BM, 2026-12-08)_ — Sonuç: ✅ onay. MusicStructure (bölüm + drop), Version 5, vfxcli structure, snapCutsToBeats (hız/ters/tutamak/geçiş/kilit/tek geri al). Sentetik 3 yapılı parçada kaçan/uydurma 0; gerçek şarkıyla denenmedi (Sağlamlaştırma).
Sahiplik dışı (kabul): AnalysisReports.cs analyze özeti 6 satır. MCP aracı yok → T2b'de. BM strict: 13/14 GEÇTİ; EditorUi = kilitli ekran.
