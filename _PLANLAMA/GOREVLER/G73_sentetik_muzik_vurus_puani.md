# G73 · Sentetik müzik üretici + vuruş bulma puanı (D9-2 parti 1)

| Alan | Değer |
|---|---|
| Faz / Gün | Dalga D9-2, parti 1 (öğrenci: "müziği kodla üret, erkene al", 2026-11-29) |
| Bağımlılık | D9 ✅ (061c11c) |
| Tahmini boyut | orta-büyük (üretici + puanlama + ölçülen zayıflıkların düzeltilmesi) |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Önce oku
1. C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D9-2_ORTAK.txt (ortak kurallar + BAĞLAM KURALI + dosya sahipliği). Senin satırın: "G73".
2. C:\Proje\CLAUDE.md (kurallar + tuzaklar; özellikle belirlenimlilik ve System.Random yasağı).
3. C:\Proje\docs\ANALIZ.md (vuruş bulmanın belgesi).
4. MyProject.Video\Analysis\BeatTracker.cs (215 satır, tamamını okuyabilirsin), AudioAnalyzer.cs (454 satır: Grep + offset ile bölüm bölüm),
   tools\VideoSandbox\Program.G45.cs içindeki `Xorshift`, `WriteWav`, `ClickTrack`, `Music` yardımcıları ve `G45Clicks` (bugünkü test kalıbı).
Aynı anda G72 (arayüz: Beats\, Timeline\) çalışıyor; onun dosyalarına dokunma.

## Görev — neden
Vuruş bulmayı bugün yalnız düz "tık" izleri ve tek basit davul döngüsüyle test ediyoruz. Gerçek müzikte doğru cevabı (vuruşların gerçek anlarını)
kimse bilmiyor. Kodla, tohumdan, müziğe benzeyen parçalar üretirsek her vuruşun anını milisaniyesine kadar biliriz: vuruş bulma bu "doğru cevap"a göre
puanlanır, zayıf olduğu durumlar sayıyla görünür, düzeltmenin işe yarayıp yaramadığı ölçülür. Lisanssız ve belirlenimli olduğu için depoya girer.

## A. Üretici — YENİ tools\Shared\SynthMusic.cs (test yardımcısı; ürün kodu değil)
- 48 kHz mono float[] üretir, `Xorshift` benzeri kendi tohumlu üreteciyle (System.Random YASAK). Aynı senaryo + tohum → bayt bayt aynı örnekler.
- Katmanlar (her biri ayrı fonksiyon, yorumda "kulağa ne gibi gelir" yaz — öğrenci öğreniyor):
  kick (frekans süpürmeli sinüs, 80→45 Hz), snare (gürültü + 180 Hz gövde), hi-hat (yüksek geçiren gürültü), 808 bas (uzun, kayan sinüs),
  akor/pad (birkaç sinüsün toplamı, yavaş zarf), piyano benzeri ton (harmonikli, üstel sönümlü), "vokal benzeri" orta bant (formantlı gürültü 300–3000 Hz),
  riser (yükselen gürültü), arka gürültü (beyaz/pembe).
- Her senaryo şunu döndürür: örnekler + **doğru vuruş listesi** (AtMs, Downbeat, Accent) + bölüm bilgisi (örn. "sessiz giriş 0–8000 ms") + beklenen BPM.
- `WriteWav(path, samples)` (G45'teki kalıp) da burada olsun. Senaryolar %TEMP%\G73_music\*.wav olarak da yazılsın (öğrenci dinleyebilsin).
- Senaryolar (her biri 30–60 sn):
  1. `net_124` — 4/4 house: kick her vuruş, snare 2–4, hi-hat sekizlik, bas, pad.
  2. `drop_150` — phonk/EDM: 8 sn neredeyse sessiz giriş (yalnız kısık pad, ~-40 dBFS) + 4 sn riser + sert drop (tam davul). Doğru vuruşlar YALNIZ drop'tan sonra.
  3. `tempo_degisimi` — ilk yarı 100 BPM, ikinci yarı 128 BPM (ani geçiş) — tek ızgaranın sınırını gösterir.
  4. `swing_96` — kick/snare düz, hi-hat swing (üçleme hissi).
  5. `bas_baskin_140` — 808 bas kick'i maskeler, kick kısık.
  6. `hiphop_vokal_90` — boom-bap davul + sürekli "vokal benzeri" orta bant.
  7. `piyano_davulsuz_72` — yalnız piyano benzeri akorlar, her 2 vuruşta bir akor; davul yok.
  8. `gurultulu_120` — 1 numaranın aynısı + beyaz gürültü (SNR ~6 dB).

## B. Puanlama — YENİ tools\VideoSandbox\Program.G73.cs
- Her senaryo: WAV yaz → `AudioAnalyzer.Analyze` → bulunan vuruşları doğru listeyle eşle (±20 ms, bire bir eşleme; bir bulunan iki doğruya sayılmaz).
  Ölç: isabet (bulunan doğru), kaçan, uydurma (doğruya eşleşmeyen), F ölçüsü, BPM hatası, oktav hatası (yarı/iki kat tempo) var mı, güven,
  sessiz bölümdeki uydurma vuruş sayısı, downbeat doğruluğu (BİLGİ). Hepsini tek bir tabloda yazdır (senaryo başına bir satır).
- Kontroller (GEÇTİ/KALDI): kullanıcıyı ilgilendiren hedefler —
  net_124 F ≥ 0,95 ve BPM ±1; gurultulu_120 F ≥ 0,90; swing_96 F ≥ 0,90 ve oktav hatası yok; bas_baskin_140 F ≥ 0,85; hiphop_vokal_90 F ≥ 0,85;
  drop_150 sessiz girişte ≤ 1 uydurma vuruş ve drop sonrası F ≥ 0,90;
  piyano_davulsuz_72: ya güven < AudioAnalyzer.LowConfidence ve uyarı var, ya da F ≥ 0,70 (uydurup "eminim" demesin);
  tempo_degisimi: önce ÖLÇ (BİLGİ); hedef her iki yarıda F ≥ 0,80.
- Belirlenimlilik: aynı senaryo iki kez üretilince örnek dizisi aynı (hash), aynı WAV iki kez analiz edilince vuruş listesi aynı.
- bilerek-boz: doğru liste 250 ms kaydırılınca F düşer; doğru listeye sahte vuruş eklenince "uydurma" sayısı artar (puanlayıcının kendisi sınanır).
- Hız (BİLGİ, strict'te kapı değil): 60 sn parçanın analiz süresi.

## C. Ölçülen zayıflıkları düzelt — MyProject.Video\Analysis\
- ÖNCE bugünkü algoritmayla tabloyu çıkar ve rapora "ÖNCE" olarak koy. Sonra hedefi tutmayan senaryoları düzelt, tabloyu "SONRA" olarak koy.
- Beklenen zayıflıklar (doğrula, varsayma): BeatTracker tek sabit ızgara kurar → (a) ızgara sessiz girişe de uzanıp uydurma vuruş koyabilir
  (çözüm adayı: onset/enerji olmayan bölgede ızgara noktası koyma), (b) tempo değişiminde ikinci yarı kayar (çözüm adayı: pencereli/parçalı tempo,
  bölüm başına ızgara), (c) swing/bas baskın durumda oktav hatası.
- Sınırlar: G45 kontrollerinin hepsi aynen geçmeli (tık izleri, güven, uyarılar). Çıktı değişiyorsa `AudioAnalyzer.Version`'ı artır (önbellekteki analysis.json
  yeniden hesaplansın) ve docs\ANALIZ.md'yi güncelle. Public imzalar aynı. Belirlenimli kalır (tek iş parçacığı, sabit sıra).
- Tempo değişimi için gereken değişiklik büyükse (≈ 200 satırdan fazla yeni kod ya da BeatTracker'ı baştan yazmak) YAPMA: ölçümü, önerdiğin yaklaşımı ve
  tahmini boyutu raporda "BM'den karar" diye yaz; tempo_degisimi kontrolünü BİLGİ bırak. Diğer düzeltmeler küçükse yap.
- EngineSandbox/EditorUiSandbox'taki vuruşa dayalı testler (G45, G46, G60, G69 tık izleri) de geçmeli: değişiklikten sonra EngineSandbox'ı koş.

## DOKUNMA
- Güvenlik/oturum kodu. _PLANLAMA'da yalnız bu dosyanın "WORKER RAPORU". git commit ATMA. Beats\ ve Timeline\ arayüz dosyaları (G72'nin).
- Müzik indirme / internetten ses ya da kod kopyalama YOK.

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] VideoSandbox ve EngineSandbox tek tek → TÜM KONTROLLER GEÇTİ (G45 dahil)
- [ ] 8 senaryo WAV'ı %TEMP%\G73_music'te; ÖNCE / SONRA tabloları raporda
- [ ] Belirlenimlilik + bilerek-boz kontrolleri

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, "Bitti sayılır" ✅/❌, ÖNCE/SONRA tabloları, derleme özeti, `git status --short`,
sorunlar, "Kendi kararım:" satırları, öğrenciye 3–6 cümle "Ne öğrendik?" (özellikle: öz-ilinti tempoyu nasıl bulur, neden yarı/iki kat tempoya kayar).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Öğrenciden 1 gerçek parça (phonk/EDM, sessiz giriş + drop) Sağlamlaştırma + demoda; `testdata\muzik\` git dışı (.gitignore BM ekler).
- İncelemede: G45 eşikleri gevşetilmemiş mi; Version artışı + ANALIZ.md; tempo değişimi kararı.

---

## WORKER RAPORU

### Değişen dosyalar
- YENİ `tools\Shared\SynthMusic.cs` — tohumlu üretici (kick, snare, hi-hat, crash, 808, pad, piyano, vokal benzeri, riser, beyaz/pembe gürültü; 8 senaryo; `WriteWav`).
- YENİ `tools\VideoSandbox\Program.G73.cs` — bire bir ±20 ms puanlama, tablo, hedef kontrolleri, belirlenimlilik, bilerek-boz, hız (BİLGİ).
- `tools\VideoSandbox\VideoSandbox.csproj` (SynthMusic Compile Link), `tools\VideoSandbox\Program.cs` (tek satır: StepG73).
- `MyProject.Video\Analysis\BeatTracker.cs` — (a) senkop düzeltmesi, (b) tempo değişiminde bölüm bölüm ızgara. Public imzalar aynı; yalnız `TempoResult.Note` eklendi.
- `MyProject.Video\Analysis\AudioAnalyzer.cs` — `Version` 2 → 3; `Note` uyarı listesine eklenir.
- `docs\ANALIZ.md` — algoritma, sınırlar, G73 puanlaması. G45 dosyasına dokunulmadı.
- `tools\EngineSandbox\Program.G60.cs` — yalnız sürüm kontrol satırı (BM izniyle).

### ÖNCE (sürüm 2)
| senaryo | BPM beklenen → bulunan | oktav | güven | doğru | bulunan | isabet | kaçan | uydurma | F | sessizde / riser | downbeat |
|---|---|---|---|---|---|---|---|---|---|---|---|
| net_124 | 124 → 124,0 | yok | 0,73 | 81 | 82 | 81 | 0 | 1 | 0,99 | – | %100 |
| drop_150 | 150 → 150,0 | yok | 0,87 | 69 | 72 | 69 | 0 | 3 | 0,98 | 0 / 2 | %100 |
| tempo_degisimi | 100/128 → 128,0 | yok | 0,38 | 90 | 102 | 61 | 29 | 41 | **0,64** | – | %0 |
| swing_96 | 96 → 96,0 | yok | 0,74 | 63 | 64 | 63 | 0 | 1 | 0,99 | – | %100 |
| bas_baskin_140 | 140 → **93,3** | (2/3 tempo) | 0,47 | 92 | 63 | 31 | 61 | 32 | **0,40** | – | %100 |
| hiphop_vokal_90 | 90 → 90,0 | yok | 0,65 | 71 | 72 | 71 | 0 | 1 | 0,99 | – | %100 |
| piyano_davulsuz_72 | 72 → bulunamadı | – | 0,00 (uyarı) | 57 | 0 | 0 | 57 | 0 | 0,00 | – | – |
| gurultulu_120 | 120 → 120,0 | yok | 0,73 | 79 | 80 | 79 | 0 | 1 | 0,99 | – | %100 |

tempo_degisimi yarıları: 100 BPM F **0,24** (11/40), 128 BPM F 0,99.

### SONRA (sürüm 3)
| senaryo | BPM beklenen → bulunan | oktav | güven | doğru | bulunan | isabet | kaçan | uydurma | F | sessizde / riser | downbeat |
|---|---|---|---|---|---|---|---|---|---|---|---|
| net_124 | 124 → 124,0 | yok | 0,73 | 81 | 82 | 81 | 0 | 1 | 0,99 | – | %100 |
| drop_150 | 150 → 150,0 | yok | 0,87 | 69 | 72 | 69 | 0 | 3 | 0,98 (drop sonrası 0,99) | 0 / 2 | %100 |
| tempo_degisimi | 100/128 → 100,0 (+uyarı) | yok | 0,75 | 90 | 91 | 90 | 0 | 1 | **0,99** | – | %0 |
| swing_96 | 96 → 96,0 | yok | 0,74 | 63 | 64 | 63 | 0 | 1 | 0,99 | – | %100 |
| bas_baskin_140 | 140 → **140,0** | yok | 0,54 | 92 | 93 | 92 | 0 | 1 | **0,99** | – | %100 |
| hiphop_vokal_90 | 90 → 90,0 | yok | 0,65 | 71 | 72 | 71 | 0 | 1 | 0,99 | – | %100 |
| piyano_davulsuz_72 | 72 → bulunamadı | – | 0,00 (uyarı) | 57 | 0 | 0 | 57 | 0 | 0,00 | – | – |
| gurultulu_120 | 120 → 120,0 | yok | 0,73 | 79 | 80 | 79 | 0 | 1 | 0,99 | – | %100 |

tempo_degisimi yarıları: 100 BPM F **1,00** (40/40), 128 BPM F 0,99. Eşleşen vuruşların ortalama sapması 0,3–1,1 ms. 60 sn analiz ≈ 0,9 sn (BİLGİ).

### Zayıflıklar: ölçülen durum
- (a) Sessiz girişe uzanan ızgara: sessiz bölümde 0 uydurma → düzeltme gerekmedi. Kalan küçük kusur: ±2 vuruş uzatması drop'tan önce riser'a 2, parça sonuna 1 fazladan vuruş koyuyor (hedefler tutuyor, dokunmadım).
- (b) Tempo değişimi: doğrulandı, düzeltildi (yeni kod ≈ 150 satır, 200 sınırının altında; BeatTracker baştan yazılmadı). Kontrol artık BİLGİ değil, GEÇTİ/KALDI.
- (c) Oktav hatası: swing'de yok. Bas baskında yarı/iki kat değil "1,5 vuruşluk noktalı kalıp" (93,3 BPM) → seyrek ızgara yerine dolu ızgara seçilerek düzeltildi.

### Bitti sayılır
- [x] ✅ `dotnet build MyProject.sln` → 0 hata (ilk denemedeki 2 hata G72'nin o sırada yazılan `G72Tests.cs`'indeydi; sonraki derlemede yok).
- [x] ✅ VideoSandbox TÜM KONTROLLER GEÇTİ (276 kontrol, G45 dahil, eşikler değişmedi). EngineSandbox tek başına TÜM KONTROLLER GEÇTİ (1658; G60 satırı güncellendikten sonra).
- [x] ✅ 8 WAV `%TEMP%\G73_music`'te; ÖNCE / SONRA tabloları yukarıda.
- [x] ✅ Belirlenimlilik (8 senaryo: örnek hash'i + iki analiz aynı) + bilerek-boz (kaydırma, sahte vuruş, bire bir eşleme, 20/21 ms sınırı, başka tohum, yanlış bölünme yok).
- EditorUiSandbox koşulmadı (BM: ekran kilitli; G46/G69 arayüz vuruş testlerini BM koşacak). VFX_PERF_STRICT ile koşulmadı.

### BM'den istek
`tools\EngineSandbox\Program.G60.cs:262` sürümü sabit 2 bekliyor; görev `Version`'ı artırmamı istiyor, dosya ise sahiplik tablomda yok (dokunmadım). Önerilen tek satır:
`an.AnalyzerVersion == MyProject.Video.Analysis.AudioAnalyzer.Version && MediaAnalysis.TryParse(an.ToJson().Replace("\"analyzerVersion\": " + MyProject.Video.Analysis.AudioAnalyzer.Version, "\"analyzerVersion\": 2")) == null` (adı da "eski sürüm önbelleği geçersiz" olsun).

**BM izin verdi, yapıldı** (yalnız bu kontrol satırı; adı "G60 eski sürüm önbelleği geçersiz").

### `git status --short` (yalnız G73'ün dosyaları; listedeki ötekiler G72 / BM)
```
 M MyProject.Video/Analysis/AudioAnalyzer.cs
 M MyProject.Video/Analysis/BeatTracker.cs
 M docs/ANALIZ.md
 M tools/EngineSandbox/Program.G60.cs
 M tools/VideoSandbox/Program.cs
 M tools/VideoSandbox/VideoSandbox.csproj
?? tools/Shared/SynthMusic.cs
?? tools/VideoSandbox/Program.G73.cs
```

### Sorunlar / sınırlar
- Sentetik parçalar gerçek müzikten kolaydır (kusursuz zamanlama, keskin davul): F 0,99 gerçek parçada 0,99 demek değildir. Gerçek phonk/EDM parçasıyla sınama hâlâ gerekli.
- Senkop ve bölme eşikleri bu 8 parça + G45/G60 izleriyle sınandı; başka ritimlerde yeniden ölçülmeli.
- Bölünmeyen durumlar: 8 sn'den kısa bölüm, A-B-A, yavaş yavaş hızlanma, %4'ten küçük ya da yarım/çift tempo değişimi.
- tempo_degisimi'nde `bpm` = 100,0 (iki bölüm eşit uzunlukta, ilki seçilir); uyarıdaki sınır 24,0 sn (gerçek 24,3; vuruş listesi doğru). Downbeat %0: vuruş şiddetleri 4 fazda birbirine çok yakın (yalnız BİLGİ).
- piyano_davulsuz_72: vuruş bulunamıyor (akorlar 1,67 sn arayla, aranan en uzun aralık 1 sn); güven 0 + uyarı verdiği için hedefi "dürüstlük" yoluyla tutuyor.

### Kendi kararlarım
- Kendi kararım: `gurultulu_120` = 1 numaranın düzenlemesi ama adındaki gibi 120 BPM.
- Kendi kararım: kick'e 4 ms'lik "tokmak tıkı" eklendi (gerçek davulda da var; algılamayı kolaylaştırır).
- Kendi kararım: "sahte vuruş" sınaması iki yönlü: bulunan listeye eklenince uydurma artar, doğru listeye eklenince kaçan artar.
- Kendi kararım: G45'in `Music`/`ClickTrack` yardımcıları yönlendirilmedi (G45 girdileri aynı kalsın).
- Kendi kararım: public imzalar aynı; yalnız `TempoResult.Note` (tempo değişimi bilgisi `warnings`'e) eklendi.

### Ne öğrendik?
Öz-ilinti, vuruş sinyalini kendisinin kaydırılmış kopyasıyla çarpar: kaydırma bir vuruş süresine eşit olunca tepecikler üst üste biner ve toplam büyür, böylece tempo bulunur.
Ama aynı tepecikler iki vuruş kaydırınca da çakışır; bu yüzden yarı ya da iki kat tempo da güçlü aday olur ve 120 BPM'e verilen hafif öncelik aradaki seçimi yapar.
Bas baskın parçada vuruş arasına giren yüksek 808'ler 1,5 vuruşluk kalıbı en güçlü aday yaptı; "ızgaranın her noktasında gerçekten ses var mı?" diye sormak hatayı yakaladı.
Tek ızgara tek tempo demektir: tempo değişince parçayı bölüp her bölüme ayrı ızgara kurmak gerekti. Doğru cevabı bilinen veri olmadan bu iki hatayı sayıyla göremezdik.

---

## BM İNCELEMESİ (2026-11-29)
- ✅ **ONAY** (strict + EditorUi gerçek fare bekliyor). BM koşusu: derleme 0 hata; VideoSandbox, EngineSandbox (1658), TimelineSandbox GEÇTİ.
- ÖNCE/SONRA ikna edici: iki gerçek zayıflık bulunup düzeltildi. Bas baskın parçada 2/3 tempo hatası (F 0,40 → 0,99); tempo değişiminde ilk yarı kayıyordu (0,24 → 1,00). Diğer senaryolarda gerileme yok, G45 eşikleri gevşetilmedi.
- Belirlenimlilik: System.Random/zaman/paralellik yok, hash kontrolleri var. Version 3 + ANALIZ.md güncel; G60 satırı BM izniyle koddaki `Version`'a bağlandı.
- Risk (kabul): eşikler (doluluk 0,85/0,90, %4 tempo, 8 sn bölüm) sentetik parçalarla ayarlandı → gerçek müzikte aşırı uyum olabilir. Sağlamlaştırma'da öğrencinin gerçek parçasıyla ölçülecek.
- Sonraya (BİLGİ): piyano/davulsuz parçada 1 sn üstü aralık aranmıyor (dürüstçe "bulunamadı" diyor); downbeat tempo değişiminde %0; riser'da 2 fazla vuruş.
