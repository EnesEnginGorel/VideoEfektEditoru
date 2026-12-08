# G76 · Kodla ses efekti (SFX) üretici + iki küçük düzeltme (Dalga T2a)

| Alan | Değer |
|---|---|
| Faz / Gün | Dalga T2a (elle edit yardımcıları, motor), 2026-12-08 |
| Bağımlılık | T1 (G74 + G75) commit'li |
| Tahmini boyut | orta |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Önce oku
1. C:\Proje\_PLANLAMA\GOREVLER\_DALGA_T2a_ORTAK.txt (ortak kurallar + BAĞLAM KURALI + dosya sahipliği). Senin satırın: "G76".
2. C:\Proje\CLAUDE.md (belirlenimlilik, System.Random yasağı, InvariantCulture, tampon yeniden kullanımı).
3. MyProject.Engine\Audio\IAudioSource.cs (tamamı), AudioMixer.cs (yalnız medya açma bölümü: Grep -n "Open("), MyProject.Engine\Model\ProjectModel.cs (MediaRef: Grep -n "class MediaRef" ± 60).
4. Bir komut ailesi örneği: CommandRegistry.Generator.cs + GeneratorCommands.cs (yeni komut nasıl kaydedilir, argüman şeması, hata biçimi, geri al).
5. tools\Shared\SynthMusic.cs (G73: tohumlu üreteç, kick/snare/riser sentez kalıbı, WriteWav) — kalıbı ürün koduna taşıyacaksın (test yardımcısı ürün kodundan çağrılmaz).
Aynı anda G77 (müzik yapısı, Video\Analysis + Intent komutları) çalışıyor; onun dosyalarına dokunma.

## Görev — neden
Edit'lerde geçişlerde ve darbelerde "whoosh", "darbe", "yükseliş" sesleri var; kullanıcılar bunları telifli kitaplıklardan arıyor. Bizim sesleri KODLA,
tohumdan üretiyoruz: telifsiz, sonsuz çeşit, belirlenimli, telefona taşınabilir (saf C#). Öğrenci formülleri öğreniyor: her sesin yorumunda
"kulağa ne gibi gelir ve hangi matematik bunu yapar" yaz (ör. "gürültüyü bant geçiren süzgeçten geçirip süzgecin frekansını 300→6000 Hz süpürünce rüzgârın geçişi gibi duyulur").

## A. Ses üretici — YENİ MyProject.Engine\Audio\Sfx\
- `SfxLibrary`: tür kataloğu (kod, ad, açıklama, parametreler: ad/aralık/varsayılan, varsayılan süre) + `float[] Render(string kind, IDictionary<string,double> params, int seed, int sampleRate = 48000)` → stereo (L,R iç içe).
- En az 8 tür: `whoosh` (süpürülen bant geçiren gürültü + sol→sağ kaydırma), `impact` (alçak sinüs gümlemesi 60→35 Hz + gürültü vuruşu), `riser` (yükselen gürültü + yükselen ton, sonda en yüksek),
  `downlifter` (tersi), `bassdrop` (808 tarzı aşağı kayan bas), `glitch` (kısa kesik tekrarlar + bit azaltma), `shutter` (fotoğraf deklanşörü tıkı), `swoosh_rev` (ters ses hissi: sessizden yükselip ani kesilen).
  Ortak parametreler: durationMs, pitch (yarım ton kaydırma), tone (karanlık↔parlak), intensity, pan; tohum çeşitlilik verir.
- Kendi tohumlu üretecin (xorshift); kanal başına tepe ≤ −1 dBFS (sınırlayıcı), başında ve sonunda tık yok (5 ms yumuşak kenar).

## B. Projeye ekleme
- Komut `addSfx {kind, atMs, params?, seed?, volume?, track?}`: sesi üretir → çalışma klasöründe/önbellekte WAV (ad = tür+parametre+tohum karması; varsa yeniden üretmez)
  → `addMedia` (audio) + `addClip` ses izine (yoksa açar) — TEK Batch, tek geri al adımı. Medyaya isteğe bağlı `synth: {kind, params, seed}` alanı yazılır
  (dosya silinirse/başka makinede yeniden üretmek için). IAudioSource.cs'te kanca: `synth` alanı olan medyanın dosyası yoksa SfxLibrary ile yeniden üret, sonra aç.
- Niyet komutu `placeSfxOnCuts {kind, on: "cuts"|"transitions"|"markers"|"beats", every?, offsetMs?, params?, seed?, volume?}`: her kesme/geçiş/işaret/vuruşa bir SFX;
  tohum her yerde `seed + i` (aynı ses tekrar etmesin). whoosh geçişin ortasına, impact kesmenin tam anına, riser kesmeden ÖNCE bitecek şekilde (süresi kadar önce) konur.
- Sorgu `listSfx` (katalog) + vfxcli `sfx` alt komutu: `vfxcli sfx list` · `vfxcli sfx render <tür> --out x.wav [--seed N] [--param ad=değer]` (öğrenci dinlesin).
- vfxmcp'ye `list_sfx` aracı EKLE (mevcut araç kalıbıyla).

## C. İki küçük düzeltme (dış LLM geri bildirimi + BM bulgusu)
1. EffectCommands.cs `CheckInsideMedia`: sınır ana medyanın süresi değil **proje (zaman çizgisi) süresi** olsun (son klip/üretici/yazının sonu; boş projede eski davranış).
   Hata metni yeni sınırı söyler. Test: 3 sn video + sonrasında 5 sn üretici → 6000 ms'ye efekt konabiliyor; zaman çizgisi dışına (> son) hâlâ hata.
2. `vfxcli check-effect <geçiş ya da üretici .sksl>` yığın izi basıyor ("Variable was not found for name: 'image'"). Geçiş/üretici dosyasını tanı: ya doğru yoldan dene (geçiş için iki kaynak, üretici için kaynaksız)
   ya da anlaşılır hata ver ("bu bir geçiş dosyası; geçişler için ... kullanın") — yığın izi stdout/stderr'e düşmesin.

## D. Kanıt — YENİ tools\EngineSandbox\Program.G76.cs (GEÇTİ/KALDI)
1. Her tür: üretildi, uzunluk = durationMs × 48 kHz (±1 örnek), tepe ≤ −1 dBFS, ilk/son 5 ms'de tık yok, NaN yok.
2. Belirlenimlilik: aynı tür + param + tohum iki kez → bayt bayt aynı; farklı tohum → farklı.
3. Türün imzası (ses doğru şeyi yapıyor mu): whoosh'ta spektral merkez zamanla artıyor ve L/R dengesi soldan sağa geçiyor; impact'te en yüksek enerji ilk 30 ms'de ve 200 Hz altında;
   riser'da RMS son çeyrekte ilk çeyreğin ≥ 4 katı; downlifter'da tersi; bassdrop'ta baskın frekans zamanla düşüyor.
4. addSfx: tek geri al adımı; proje kaydı + yeniden yükleme; WAV silinince render yeniden üretip aynı sesi karıştırıyor (karışım karmaşası aynı).
5. placeSfxOnCuts: 3 kesmeli projede 3 SFX, doğru anlarda (riser bitişi kesmede ±1 kare), tohumlar farklı.
6. Dışa aktarma: SFX'li projenin mixdown'ında SFX anında enerji artışı var (AudioMixdown).
7. C-1 ve C-2 testleri; bilerek-boz: bilinmeyen tür → "bunu mu demek istediniz" ipucu; aralık dışı param → aralığı söyleyen hata.
- Davranış korunur: EngineSandbox (hepsi), RenderSandbox, McpSandbox, VideoSandbox aynen GEÇTİ. Türlerin WAV'larını %TEMP%\G76\ altına yaz (öğrenci dinleyecek).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata, yeni uyarı yok
- [ ] D 1–7 GEÇTİ; listelenen sandbox'lar aynen GEÇTİ
- [ ] docs\VFXCLI.md (sfx), PROJE_BICIMI.md (synth alanı), MCP.md (list_sfx) eklendi
- [ ] Raporda motor↔arayüz eşleme listesi ("arayüz T2b'de")

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, maddeler ✅/❌, sandbox özetleri, `git status --short`, %TEMP%\G76 WAV listesi,
sorunlar/tahminler, öğrenciye 3–6 cümlelik "Ne öğrendik?" (bir sesin matematiği: gürültü + süzgeç + zarf).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İnceleme: saf C# mı (ffmpeg yok), tohum disiplini, IAudioSource kancası eş zamanlılıkta güvenli mi (aynı WAV'ı iki iş parçacığı yazmasın: .part + taşı), CheckInsideMedia değişikliği eski testleri bozmadı mı.
- T2b (öğrenci başında): editörde "Ses efekti ▾" düğmesi + önizleyerek dinleme + "kesmelere ses koy".

---

## WORKER RAPORU

**Durum: ✅ bitti (commit atılmadı).** `dotnet build MyProject.sln` 0 hata, yeni uyarı yok.

### Maddeler
- ✅ A. Ses üretici: `MyProject.Engine\Audio\Sfx\` — `SfxLibrary` (8 tür kataloğu + `Render` + `Validate` + `CacheKey`), `SfxKinds` (formüller, her birinin yorumunda "kulağa ne gelir / hangi matematik"), `SfxDsp` (xorshift, TPT bant geçiren süzgeç, alçak geçiren, eşit güçlü pan), `SfxFiles` (WAV yazma `.part`→taşı, önbellek, `Restore`) + `SynthSpec`, `WavFileAudioSource` (saf C# WAV okuyucu, ffmpeg'siz).
- ✅ B. `addSfx`, `placeSfxOnCuts` (cuts/transitions/markers/beats; tohum seed+i; whoosh ortaya, impact kesmede, riser kesmede biter, downlifter kesmede başlar; en çok 200), `listSfx` (CommandRegistry.ListSfx), `vfxcli sfx list|render`, MCP `list_sfx`. IAudioSource kancası: `FfmpegAudioSource.Open` → `SfxFiles.Restore` (dosya yoksa synth'ten yeniden üret).
- ✅ C-1 `CheckInsideMedia`: sınır = zaman çizgisi (klip/yazı sonu; videosuz projede tuval süresi dahil; çizgi boşsa eski davranış).
- ✅ C-2 `EffectTrial.Check`: geçiş/üretici dosyasında ağırlık ölçülmez; `Kind` + `Note` alanları, `vfxcli check-effect` yığın izi yerine `{"ok":true,"kind":"transition","note":…}` döner.
- ✅ Docs: VFXCLI.md, MCP.md, PROJE_BICIMI.md (G76 bölümleri sona eklendi).

### Sandbox
- EngineSandbox (hepsi, G77 dahil) TÜM KONTROLLER GEÇTİ (1786); G76 bölümü 66 kontrol GEÇTİ (D1–D7 + C1/C2).
- RenderSandbox GEÇTİ (854) · McpSandbox GEÇTİ (143; araç sayısı 19) · VideoSandbox GEÇTİ (352; ilk koşuda "Yetim ffmpeg" kontrolü G77'nin paralel ffmpeg'i yüzünden kalmıştı, boş makinede tekrar GEÇTİ).
- check.ps1 ve EditorUiSandbox koşulmadı (görev gereği).

### Sahiplik listesi DIŞI zorunlu küçük eklemeler (BM dikkat)
- `ProjectDocument.cs`: `MediaRef.Synth` (SynthSpec) alanı; `ProjectDocument.Json.cs`: `synth` yaz (yalnız doluysa) + `ReadSynth` (doğrulamalı). Eski projeler bayt bayt aynı, schemaVersion aynı.
- `tools\McpSandbox\Program.cs`: sabit "18 araç" → `ExpectedTools.Length` ve `list_sfx` eklendi (G77 de araç eklerse aynı listeye ekler).
- `tools\EngineSandbox\Program.cs`: `T_G76();` tek satır. `tools\vfxcli\Program.Sfx.cs` yeni dosya (sfx alt komutu).

### Motor↔arayüz eşlemesi (arayüz T2b'de — şimdilik yalnız komut/vfxcli/MCP)
| Yetenek | Komut × argüman | Arayüz (T2b) |
|---|---|---|
| Tek ses ekle | `addSfx {kind, atMs, params{durationMs,pitch,tone,intensity,pan}, seed, volume, track}` | "Ses efekti ▾" menüsü + önizleyerek dinleme |
| Kesmelere ses koy | `placeSfxOnCuts {kind, on, every, offsetMs, fromMs, toMs, params, seed, volume, track, media}` | "Kesmelere ses koy" iletişim kutusu |
| Katalog | `listSfx` / `CommandRegistry.ListSfx()` | menü içeriği (ad, açıklama, ayar aralıkları) |
| Dinleme | `SfxLibrary.Render` + `vfxcli sfx render` | önizleme düğmesi |

### %TEMP%\G76\ WAV'lar
whoosh, impact, riser, downlifter, bassdrop, glitch, shutter, swoosh_rev (hepsi `%TEMP%\G76\<tür>.wav`) + mixdown.wav (video sesi + impact 2000 ms'de). Önbellek: `%TEMP%\G76\cache\`.

### Sorunlar / tahminler
- Varsayılan önbellek `%LOCALAPPDATA%\VideoEfektEditoru\sfx` (`SfxFiles.CacheDirectory` ile değişir); proje başka makineye taşınınca `path` o makinede yoksa `synth`'ten yeniden üretilir (yalnız yazılabilir klasör varsa; yoksa sesi açarken Türkçe hata).
- Ses formülleri değişirse `SfxLibrary.Version` artırılmalı (önbellek adına girer).
- Belirlenimlilik aynı makine/aynı .NET'te bayt bayt; farklı CPU'da Math.Sin/Pow son basamak farkı teorik olarak mümkün (telefon portunda altın test verisi önerilir).
- `placeSfxOnCuts` çakışan sesler için `addClip` kuralıyla yeni ses izi açar (200 ses sınırı var).
- `git status --short` (G77 dosyaları dahil, benimkiler): Audio\Sfx\*, CommandRegistry.Sfx.cs, SfxCommands.cs, EffectCommands.cs, EffectTrial.cs, IAudioSource.cs, CommandRegistry.cs, ProjectDocument(.Json).cs, vfxcli (Program.cs, Program.Sfx.cs), vfxmcp\VfxTools.cs, Program.G76.cs, McpSandbox\Program.cs, EngineSandbox\Program.cs, docs.

### Ne öğrendik?
Bir sesin matematiği üç parçadır: kaynak + süzgeç + zarf. Beyaz gürültü her frekansı eşit içerir ("ssss"); bant geçiren süzgeç yalnız merkez frekansı çevresini bırakır, merkezi 300→6000 Hz süpürünce (frekans oktavla, yani logaritmik artar) karanlık bir uğultu parlak bir rüzgâra dönüşür — whoosh budur. Zarf sesin zamandaki yüksekliğidir: çan biçimli (sin²) zarf "gelir-geçer-uzaklaşır", u³ gibi hızlanan zarf "yükselip kesilir" hissi verir. Darbe için ise gürültü yerine alçalan frekanslı bir sinüs (60→35 Hz) kullanılır: faz her örnekte 2π·f/fs eklenerek birikir, böylece frekans değişirken dalga kopmaz. Tohumlu rastgele sayı (xorshift) sayesinde aynı tarif her zaman aynı sesi, başka tohum aynı türün başka çeşidini verir.

---

## BAŞMÜHENDİS İNCELEMESİ
_(BM, 2026-12-08)_ — Sonuç: ✅ onay. 8 tür saf C# tohumlu SFX, addSfx/placeSfxOnCuts/listSfx, vfxcli sfx, MCP list_sfx, synth tarifinden yeniden üretme; CheckInsideMedia → zaman çizgisi süresi; check-effect geçiş/üreticide anlaşılır sonuç.
Sahiplik dışı (kabul): ProjectDocument(.Json).cs synth alanı (gerekli; yalnız kullanılınca yazılıyor), McpSandbox araç sayısı. BM strict (%TEMP%m_check_strict_t2a.txt): 13/14 GEÇTİ; EditorUi = kilitli ekran (T1 ile aynı). Öğrenci WAV'ları dinleyecek: %TEMP%\G76\.

### TASLAK (iş sürüyor — worker günceller)
- Yazıldı: MyProject.Engine\Audio\Sfx\ (SfxDsp, SfxLibrary, SfxKinds, SfxFiles+SynthSpec, WavFileAudioSource), Commands\SfxCommands.cs + CommandRegistry.Sfx.cs, vfxcli `sfx`, vfxmcp `list_sfx`, EngineSandbox Program.G76.cs, docs (VFXCLI/MCP/PROJE_BICIMI).
- Sahiplik listesi dışı, zorunlu küçük eklemeler: ProjectDocument.cs (MediaRef.Synth), ProjectDocument.Json.cs (synth yaz/oku), McpSandbox/Program.cs (araç sayısı 18 → ExpectedTools.Length + list_sfx).
- Derleme: G77'nin yarım MediaAnalysis.Structure değişikliği derlemeyi engelliyordu; bekleniyor.
