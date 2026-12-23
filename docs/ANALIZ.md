# Analiz katmanı ("anlama katmanı"): vuruş, sessizlik, ses yüksekliği, lint (G45)

Yapay zekâ (ve kullanıcı) videoyu **duyamaz**: müziğin vuruşu nerede, nerede sessizlik var, ses ne kadar yüksek, çıktıda göze batan bir hata var mı?
Bu katman sesi ve görüntüyü **bir kez** analiz edip makinece okunur `analysis.json` yazar; `vfxcli` ve MCP bu dosyayı kullanır
("müziğin her vuruşuna flaş" gibi kurgu bu olmadan yapılamaz).

Kod: `MyProject.Video\Analysis\` (ses okuma, FFT, onset, tempo, ffmpeg ölçümleri; Skia/efekt bilmez) ·
`MyProject.Engine\Analysis\` (analysis.json + önbellek, proje zamanına çevirme, vuruşa yerleştirme, `ProjectLint`, `Moments`) ·
`vfxcli analyze|beats|silence|loudness|lint|moments` ve aynı adlı MCP araçları (aynı Engine kodu: `AnalysisReports`).

**Belirlenimli:** aynı dosya → bayt bayt aynı `analysis.json` (tek iş parçacığı, float toplama sırası sabit, `System.Random` yok, dosyaya saat/tarih yazılmaz).

## 1. analysis.json biçimi

Dosya, analiz edilen medyanın (çalışma kopyasının) yanındadır: `<dosya adı uzantılı>.analysis.json` (örn. `5ad5fff25e3884c2.mp4.analysis.json`).
Önbellek: şema + çözümleyici sürümü aynı **ve** kaynağın boyutu ile son değişiklik zamanı aynıysa dosya olduğu gibi okunur (ffmpeg çalışmaz, dosya yeniden yazılmaz;
ikinci çağrı ≤ 200 ms). Kaynak değişirse ya da dosya bozuksa yeniden hesaplanıp düzeltilir. Yazma `.part` → geri okuyup doğrula → taşı. Zamanlar tamsayı **ms**, alan adında birim vardır.

| Alan | Anlam |
|---|---|
| `schemaVersion` | 1 |
| `analyzerVersion` | Algoritma sürümü (değişince eski analizler geçersiz olur) |
| `source.sizeBytes`, `source.modifiedUnixMs`, `source.durationMs` | Kaynağın parmak izi; ilk ikisi eşleşmezse yeniden hesaplanır |
| `warnings[]` | Düşük güven, bozuk dosya, sahne taraması uyarıları (Türkçe metin) |
| `audio.hasAudio` | Ses izi var mı. Yoksa yalnız bu alan (`false`) yazılır — hata değildir |
| `audio.bpm` | Tempo, 1 ondalık |
| `audio.confidence` | Tempo/vuruş güveni 0–1 (< 0,3 = düşük, `warnings`'te uyarı) |
| `audio.beats[]` | `{atMs, strength 0–1, downbeat, accent}` — tempo ızgarasındaki vuruşlar |
| `audio.onsets[]` | `{atMs, strength 0–1}` — bütün ani ses artışları (vuruşlardan çok olabilir) |
| `audio.silenceParams` | `{thresholdDb, minMs}` — `silences` hangi ayarla bulundu (varsayılan −35 dB, 400 ms) |
| `audio.silences[]` | `{startMs, endMs}` |
| `audio.loudness` | `{integratedLufs, lra, truePeakDbtp, shortTermLufs[{atMs, lufs}]}` |
| `audio.structure` | G77: `{sections[{startMs, endMs, kind, energy}], drops[{atMs, strength}]}` — müziğin bölümleri (kind: `intro`, `build`, `drop`, `break`, `outro`, `verse`) ve drop anları; bölümler boşluksuz, ilki 0'da, sonuncusu süre sonunda biter |
| `audio.levels` | G60: `{stepMs 10, count, encoding "base64-u8", full, bass, mid, high}` — her bant 10 ms'de bir bayt (0–255 = 0–1 düzey), base64 |
| `video.sceneCuts[]` | `{atMs, score}` — yalnız video medyasında (`SceneDetector`, eşik 0,4) |
| `clipScore` | (G86, isteğe bağlı) `{version, samplesPerSecond, width, height, samples[{atMs, sharpness, exposure, motion, dx, dy, score}], accelPeakMs?, accelPeak?}` — bkz. "Klip an puanı" |

```json
{
  "schemaVersion": 1,
  "analyzerVersion": 6,
  "source": { "sizeBytes": 3060959, "modifiedUnixMs": 1790000000000, "durationMs": 30016 },
  "warnings": [],
  "audio": {
    "hasAudio": true,
    "bpm": 120.0,
    "confidence": 0.978,
    "beats": [ { "atMs": 301, "strength": 0.83, "downbeat": false, "accent": false }, { "atMs": 801, "strength": 0.8, "downbeat": true, "accent": false } ],
    "onsets": [ { "atMs": 301, "strength": 1.0 } ],
    "silenceParams": { "thresholdDb": -35.0, "minMs": 400 },
    "silences": [ { "startMs": 309, "endMs": 800 } ],
    "loudness": { "integratedLufs": -26.7, "lra": 0.3, "truePeakDbtp": -2.9, "shortTermLufs": [ { "atMs": 1000, "lufs": -31.2 } ] }
  },
  "video": { "sceneCuts": [ { "atMs": 2000, "score": 0.724 } ] }
}
```
`shortTermLufs`: her saniyede biten **400 ms'lik anlık** (momentary) ses yüksekliği — "en yüksek an"ı bulmak için (EBU'nun 3 sn'lik "short-term" değeri değil; ad şemaya baştan böyle verildi).

**Proje düzeyi:** projedeki her ses/video medyası ayrı analiz edilir (yeniden hesaplama yok). Klip zamanları proje zamanına çevrilir:
`proje anı = klibin startMs'i + (kaynak anı − inMs) için geçen süre` (hız sabitse fark / hız; keyframe'li hızda `Timeline` ile aynı integral çözülür).
Klibin kırpılan (inMs–outMs dışı) kısmındaki vuruşlar/sessizlikler atılır; sessiz (muted) izdeki klipler sayılmaz. Birden çok ses varsa **zaman çizgisinde en çok yer kaplayan** medya esas alınır
(vuruşlar için: onun güveni < 0,3 ise güveni yeterli başka medya); `--media md_2` / `media: "md_2"` ile açıkça seçilir.

## 2. Algoritmalar — "kulakla ne yapar"

### FFT (Fourier dönüşümü) neyi gösterir?
Bir ses parçası (2048 örnek ≈ 43 ms) tek bir dalga gibi görünür ama aslında çok sayıda sinüsün toplamıdır. FFT bu toplamı ayırır: "hangi frekansta ne kadar enerji var".
Bas davul 40–80 Hz'de, trampet 200 Hz–5 kHz'de, hi-hat 8 kHz'in üstünde görünür. Kendi yazdığımız radix-2 FFT, pencereyi Hann çan eğrisiyle çarpar (kenarlardaki ani kesilme sahte frekans üretmesin).

### Onset (ani ses artışı) — "vuruş = birden çok frekansta aynı anda enerji sıçraması"
48 kHz stereo → mono; 2048'lik pencereler 512 örnek (10,7 ms) adımla kaydırılır. Her pencerede 20 frekans bandının logaritmik genliği alınır (kulak sesi logaritmik duyar).
**Spectral flux** = bir önceki pencereye göre bantlardaki yalnız ARTIŞLARIN toplamı: davul vuruşunda birçok bant aynı anda yükselir, flux tepe yapar; sürekli bir ton ya da gürültüde flux düşük kalır.
Tepe seçimi: çevresindeki ±32 ms'nin en yükseği, yerel ortalama + 0,8 standart sapmanın üstünde ve genel tepenin %8'inden büyük. Zaman, 1 ms'lik ince zarfta (ardışık örnek farklarının kareleri: kısa keskin sesi vurgular) en sert yükselişin olduğu milisaniyeye ince ayarlanır
(sonuç gerçek vuruşa genellikle 1–2 ms yakın). `strength` = flux / en güçlü onsetin fluxu.

### Tempo — "neden öz-ilinti (autocorrelation)?"
Her onset 1 ms çözünürlüklü bir vuruş sinyaline küçük bir tepecik olarak konur. Müzik tekrarlıdır: sinyali bir vuruş süresi kadar kaydırınca tepecikler yeniden üst üste biner ve çarpımlarının toplamı büyür.
Bütün kaydırmalar (300–1000 ms = 200–60 BPM) denenir; en yüksek olan vuruş aralığıdır. Yarım/çift tempo karışmasın diye 120 BPM civarına hafif öncelik verilir.
Sonra **faz + hafif tempo araması**: ızgaranın (başlangıç + k·aralık) onsetlere en çok oturduğu başlangıç ve aralık bulunur; her ızgara noktası ±60 ms içindeki onsete yapıştırılır ve yapışanlara doğru çizgi uydurulur (BPM ince ayarı; sabit tempoda hata ≪ 0,1 BPM).
`confidence` = onsetlerin gücünün ne kadarının ızgaraya oturduğu (rastgele bir ızgaranın tutturacağının üstü) ile öz-ilinti tepesinin geometrik ortalaması: düzenli tıkta ≈ 1, gürültüde ≈ 0.

**Neden yarı / iki kat / "1,5 kat" tempo?** Öz-ilinti yalnız "bu kaydırmada tepecikler ne kadar üst üste biniyor" diye sorar. Vuruş aralığının iki katı da tekrar eder (yarı tempo);
vuruş arasına giren yüksek sesler (senkoplu 808 bas) ise 1,5 vuruşluk "noktalı" kalıbı gerçek vuruştan güçlü gösterebilir.

**Senkop düzeltmesi (G73, sürüm 3; ölçüt G99, sürüm 6):** en yüksek puanlı ızgara, vuruşun kendisi değil 1,5 vuruşluk kalıp olabilir. Öteki öz-ilinti tepelerinden biri şu dört koşulu
sağlarsa o seçilir (birden çoksa en yüksek puanlısı): (1) puanı en iyinin en az %60'ı; (2) seçilenle aynı onaltılık nota ızgarasında (oranı 6/4, 5/4, 7/4…; yarım/çift tempo değil);
(3) noktaları en az seçileninkiler kadar dolu (en çok 0,05 eksik); (4) onset gücünün en az 1,25 katını açıklıyor. Ölçüt görelidir: davulun sustuğu bölümü olan müzikte doğru ızgara da %81–88 doludur,
eski "en az %90 dolu" eşiği onu eliyordu (dnb 180 → 120, funk 128,6 → 85,7, kanay 140 → 93,3). 55 parçada sınandı: 11 gerçek müzik ve 8 çeşitlemesi, 20 sentetik, 16 üretilmiş. Sayıların her biri ±0,03 (oran: 1,22–1,45) oynayınca sonuç değişmiyor.
(2) olmadan tempo değiştiren parçada öteki bölümün temposu aday sanılıyordu.

**Tempo değişimi (G73, sürüm 3):** parçanın (≥ 16 sn) ilk 10 sn'si ile son 10 sn'si %4'ten çok farklı tempo verirse (yarım/çift tempo sayılmaz), onsetlerin en çok açıklandığı sınır anı aranır
(solu ilk, sağı son ızgara). Her yan en az 8 sn olmalı, güveni ≥ 0,3 olmalı ve iki ızgara birlikte tek ızgaradan onset gücünün en az %15'ini daha açıklamalı; o zaman her bölüme kendi ızgarası kurulur
(her yan yeniden bakılır, en çok 3 düzey). `bpm` en uzun bölümün temposu, `confidence` süreyle ağırlıklı ortalama olur ve `warnings`'e "Tempo parça içinde değişiyor (…)" satırı yazılır.

### Vuruş şiddeti (C41-M4) ve accent
`strength = 0,45·onset + 0,25·spektral kontrast + 0,20·RMS + 0,10·bas enerjisi` — her bileşen, vuruşların arasındaki en büyük değere bölünerek 0–1'e normalize edilir (ağırlıklar sabit).
Onset = flux, kontrast = 6 frekans grubunda tepe/çukur oranı, RMS = pencerenin ses şiddeti, bas = 23–140 Hz. **Accent** = en güçlü %10 vuruş ("drop" adayı); ortancanın en az 0,15 üstünde olmayan vuruş accent olmaz (düz tık izinde accent beklenmez).
**Downbeat** (ölçü başı): 4/4 varsayılır; 4 olası fazdan şiddet toplamı en büyük olan.

### Sessizlik
**Saf C#** (G75, `PcmSilence.cs`; ffmpeg yalnız sesi çözüp ham PCM verir). Kural ffmpeg `silencedetect` ile aynı: **bütün kanallarda |örnek| eşiğin altında** olan KESİNTİSİZ bir dizi en az `minMs` sürerse sessizlik; ilk gürültülü örnekte biter. Eşik dBFS: genlik = 10^(dB/20) (−35 dB ≈ tam ölçeğin %1,8'i, varsayılan en kısa 400 ms; `--threshold-db`, `--min-ms` ile değişir). Her 6 dB genliği yarıya indirir.
Kulağa: **−35 dB** konuşma arası nefes/oda sesini sessizlik sayar, kısık konuşmayı saymaz; **−50 dB** yalnız neredeyse sıfır boşlukları; **−25 dB** sessiz müzik bölümlerini de sayar. Başka ayarla sorulursa yeniden taranır, önbelleğe yazılmaz. Dosya sessizlikle bitiyorsa son aralık dosya sonuna (verilen süre ipucuna, yoksa okunan sesin süresine) kadar kapatılır.
Ses 100 ms'lik parçalarla işlenir; bellek dosya uzunluğuna bağlı değildir. Eski ffmpeg yolu `FfmpegSilenceReference` adıyla yalnız test/karşılaştırma için durur.
**Yalnız öneri listesidir; hiçbir kesme uygulanmaz** (o kullanıcı onayı gerektirir).

### Ses yüksekliği
**Saf C#** (G75, `EbuR128.cs`): EBU R128 / ITU-R BS.1770-4. Entegre LUFS (kapılı tüm parça), LRA (ses yüksekliği aralığı, LU), gerçek tepe dBTP, 1 sn adımlı anlık seri. Sosyal medya hedefi entegre **−14 LUFS (±2)**, gerçek tepe **≤ −1 dBTP**.
- **K-ağırlıklama**: kulak basları az, 2–4 kHz'i çok duyar. Önce yüksek raf süzgeci (2 kHz üstü ≈ +4 dB), sonra 38 Hz yüksek geçiren (derin bas kesilir); katsayılar örnek hızından hesaplanır (çift doğrusal dönüşüm, `tan(π·f0/fs)`). Sonra 400 ms bloklarda `LUFS = −0,691 + 10·log10(Σ kanal ağırlığı · ortalama(örnek²))`. Pembe gürültü (bas ağırlıklı) gibi sinyallerde ağırlıklamasız ölçüm yaklaşık 0,3 LU kayar; sandbox bunu bilerek-boz ile kanıtlar.
- **Kapılama**: entegre değerde −70 LUFS altı bloklar (mutlak kapı) ve kalanların ortalamasının 10 LU altı (göreli kapı) atılır — sessiz boşluklar ve uğultu ortalamayı aşağı çekmesin, "konuşulan kısım ne kadar yüksek" ölçülsün. LRA'da 3 sn'lik pencereler, göreli kapı −20 LU, kalanların %95 − %10 dilimi farkı.
- **Gerçek tepe**: 4× aşırı örnekleme (polifaz, pencereli sinc FIR); örnekler arası tepe DA çıkışında kırpılma yapabilir.
- **Anlık seri**: `atMs = k·1000` noktası, k·1 sn'den sonraki ilk 100 ms adımında biten 400 ms penceredir (ffmpeg ebur128 satır zamanı `0,0999792…` biçiminde bir örnek eksik yazıldığından eski ayrıştırıcı hep bu hizayı verdi; aynen korundu). 10 sn'lik dosya → 9 nokta.
- **Kanallar**: AudioReader sesi hep 48 kHz stereo verir; stereo: sol + sağ ağırlık 1,0. Mono kaynak ffmpeg'de −3 dB ile iki kanala yayılır (LUFS aynı kalır); gerçek tepe için kaynağın kanal sayısı ffprobe ile okunur ve mono'da +3,01 dB düzeltilir. 5.1 kaynak stereoya indirilmiş ölçülür (ffmpeg'in 5.1 ağırlıklarından küçük fark çıkabilir). Ses 16 bit tamsayıya çevrildiğinden 0 dBFS üstü taşmalar (AAC kod çözme) kırpılır: bu durumda gerçek tepe ffmpeg'inkinden ~1 dB düşük çıkabilir.

Saf C# − ffmpeg farkı (VideoSandbox G75, 9 dosya: sinüs, pembe gürültü, konuşma, tek kanal, sessiz biten, SynthMusic ×2, mp4, mono):

| Ölçü | En kötü fark | Tolerans |
|---|---|---|
| Entegre LUFS | 0,0 LU | ±0,3 |
| LRA | 0,4 LU (sessizlikle biten dosya; 3 sn pencere kapı sınırı) | ±1,0 |
| Gerçek tepe | 0,1 dB | ±0,5 |
| Anlık seri (9–39 nokta) | 0,0 LU, nokta sayısı aynı | ±0,5 |
| Sessizlik uçları (6 ayar × 9 dosya) | 0 ms, aralık sayısı aynı | ±25 ms |

`AudioAnalyzer.Version` 3 → 4 (önbellekteki eski ffmpeg değerleri yenilenir). Eski ffmpeg yolları `FfmpegLoudnessReference` / `FfmpegSilenceReference` adıyla yalnız test için durur.

### Ses düzeyi zarfları (G60 `audio.levels`) — modülatörün "level" kaynağı
Aynı FFT penceresinden (2048 örnek, 10,7 ms adım) dört bant genliği çıkar: **full** (tüm sesin RMS'i), **bass** (≤ 150 Hz, FFT kutuları 1–6), **mid** (150 Hz–2 kHz), **high** (2 kHz üstü, 16 kHz'e kadar). Pencere merkezleri arasında doğrusal ara değerle **10 ms'lik ızgaraya** alınır, sonra her bant **kendi parçasının %95'lik dilimine** bölünüp 0–1'e (bayt: 0–255) kıstırılır: en gürültülü %5 tavana yapışır, tek bir ani tepe bütün zarfı bastırmaz.
Gözle: bas bandı davul/bas gitar yükselince, tiz bandı hi-hat/cızırtı yükselince dolar; 60 Hz'lik saf sinüs yalnız bass'ı, 5 kHz'lik yalnız high'ı doldurur. `analyzerVersion` 1 → 2: eski analysis.json önbelleği geçersiz sayılır ve bir sonraki `analyze`'da kendiliğinden yenilenir (render sırasında hesaplanmaz).

### Müzik yapısı (G77 `audio.structure`) — "giriş, yükseliş, drop"
Edit yapan kişi müziğin yapısına göre keser: sakin girişte yavaş planlar, yükselişte hızlanan kesmeler, drop'ta en güçlü an + darbe. `MusicStructureAnalyzer` (`MyProject.Video\Analysis\MusicStructure.cs`, saf C#, belirlenimli) bunu **mevcut analizden** çıkarır; ses yeniden çözülmez: girdi 10 ms'lik düzey zarfları (`levels`) + vuruşlar + onset'ler.
**Grafikte ne arıyoruz?** Müziği ÖLÇÜ (4 vuruş) ölçü kesip her ölçüye beş sayı veririz: ortalama toplam düzey (E), bas (B), tiz (H), orta (M) ve onset yoğunluğu (D). Bu sayıları ölçü ölçü çizince bölümler basamak gibi görünür: intro = düşük ve düz çizgi; build = yükselen eğim (riser tizde, davul rulosu onset yoğunluğunda yükselir); drop = bir ölçü başında toplam düzey VE basın birden sıçraması (kulağın "bas düştü" dediği şey); break = drop'tan sonra düşen çizgi; outro = sondaki düşüş.
Yöntem, sırayla:
1. **Ölçü ızgarası.** Ölçü başının hangi vuruşta olduğu çözümleyicinin `downbeat` tahminine bırakılmaz (düz davulda 1. vuruşu 3. ile karıştırır): vuruş başına özet çizilir, her vuruşun solundaki 4 ve sağındaki 4 vuruşun farkı (yenilik) toplanır; bölüm değişimleri ölçü başında olduğundan değişimi en çok toplayan faz ölçü başıdır. Değişim yoksa (düz parça) `downbeat` tahmini kalır.
2. **Drop.** Bir ölçü başı için: sonraki 2 ölçünün ortalaması − önceki 2 ölçünün ortalaması (toplam düzeyde ≥ 0,15, sonrası ≥ 0,35); sıçrama tam o ölçü başında olmalı. Puan = %40 toplam + %60 bas sıçraması (bas ağırlıklı çünkü yükselişteki davul rulosu toplam düzeyi basamak basamak artırır ama bası artırmaz). Güç 0–1; 0,3'ten zayıf drop listeye girmez. Anı bas bandının "önce–sonra ortası"nı geçtiği yerden bulunup en yakın vuruşa oturtulur.
3. **Build.** Her drop'tan geriye yürünür: toplam düzey + tiz her ölçüde bir öncekinden ≥ 0,005 fazla olduğu sürece yükseliş sürer; ≥ 2 ölçü ve toplam ≥ 0,10 yükseliş = build, başlangıcı o ölçü.
4. **Kalan sınırlar.** Yenilik eğrisi (iki ölçü sol/sağ özet farkı; ağırlıklar: E 1, B 0,6, H 0,2, M 0,2, D 0,15); yerel tepeler ≥ max(0,28; en güçlü yeniliğin %40'ı) sınır olur; kenara 2 ölçüden yakın olmaz, build'in içinde olmaz, bölüm en az 2 ölçü.
5. **Ad.** Drop'la başlayan = `drop`; build = `build`; ilk bölüm düşük enerjiliyse `intro`; sondaki düşük = `outro`; drop'tan/verse'ten sonra enerjisi yarıya inen = `break`; gerisi `verse`. Düz parçada tek `verse`.
`AudioAnalyzer.Version` 4 → 5 (önbellekteki eski analizler yenilenir). Komutlar: `vfxcli structure <video|proje> [--json] [--add-markers]`, `analyze` özetinde `sectionCount` + `firstDropMs`; müziğe göre kesme için `snapCutsToBeats` ([PROJE_BICIMI.md](PROJE_BICIMI.md) "G77").
**Ölçülen doğruluk** (`VideoSandbox` Program.G77.cs; 10 sentetik parça, sınır ±1 ölçü, drop ±1 vuruş, bire bir):

| Parça | Doğru sınır | Bulunan | İsabet | Kaçan | Uydurma | Drop (doğru/bulunan/isabet) | Bölüm adları |
|---|---|---|---|---|---|---|---|
| drop_150 (giriş, yükseliş, drop) | 2 | 2 | 2 | 0 | 0 | 1 / 1 / 1 | intro>build>drop |
| yapi_128 (giriş, yükseliş, drop, kırılma, drop) | 4 | 4 | 4 | 0 | 0 | 2 / 2 / 2 | intro>build>drop>break>drop |
| yapi_120 (giriş, yükseliş, drop, çıkış) | 3 | 3 | 3 | 0 | 0 | 1 / 1 / 1 | intro>build>drop>outro |
| net_124, tempo_degisimi, swing_96, bas_baskin_140, hiphop_vokal_90, piyano_davulsuz_72, gurultulu_120 (düz) | 0 | 0 | – | – | 0 | 0 / 0 / – | verse |

Dürüst sınırlar: ayarlar bu 10 parçayla yapıldı (gerçek şarkıda bölümler daha yumuşak geçer; kesin sonuç için kulakla bakın); birbirine benzeyen iki bölüm (verse/nakarat) ayrılmaz; 2 ölçüden kısa bölüm bulunmaz; yükseliş başı, riser çok yumuşak başlıyorsa bir ölçü geç çıkabilir.

### Vuruş bulmanın puanı (G73) — "doğru cevabı bilinen" sentetik müzik
Gerçek parçada vuruşların gerçek anını kimse bilmez. `tools\Shared\SynthMusic.cs` tohumdan, bayt bayt tekrarlanabilir 8 parça üretir (house, sessiz giriş + drop, tempo değişimi, swing,
bas baskın, boom-bap + vokal benzeri, davulsuz piyano, gürültülü) ve her vuruşun anını verir. `VideoSandbox` (Program.G73.cs) bulunan vuruşları ±20 ms ile bire bir eşler ve
F ölçüsünü hesaplar (2·isabet / (doğru + bulunan); 1 = kusursuz). Parçalar dinlemek için `%TEMP%\G73_music`'e yazılır. G77: aynı üretici yapı için de doğru cevap verir (`SynthTrack.Parts`, `DropsMs`; iki yeni parça `yapi_128`, `yapi_120`; `StructureScenarioNames` 10 adı sayar, G73'ün `ScenarioNames` listesi 8 kalır); parçalar `%TEMP%\G77_music`'e yazılır.

## 3. Lint (C46) — `ProjectLint`
Bulgu: `{kind, severity: "error"|"warning"|"info", atMs, message}`; `message` Türkçe: ne yanlış + nasıl düzelir. `ok` = hiç `error` yok. Tür başına en çok 20 bulgu (fazlası "…ve N daha" bilgisi).

**Render'sız (`--fast` yalnız bunlar; proje JSON'u, isteğe bağlı analysis.json):**

| kind | severity | Kural |
|---|---|---|
| `stacked_effect` | warning | Aynı efekt kodu, başlangıçlar arası < 300 ms |
| `repeated_effect` | warning | 60 sn içinde aynı efekt > 2 kez. **Muaf (sürekli görünüm efektleri):** vignette, colorgrade, filmgrain, letterbox, tint, duotone, mono, exposure, hueshift, crt, scanline, vhs, dither, posterize, halftone, sketch, emboss, threshold, invert, lightleak |
| `flash_rate` | warning | Saniyede > 3 "darbe" (flash, strobe, shockring, zoompunch): ışığa duyarlılık / nöbet riski (WCAG 2.3.1) |
| `gap` | warning | ≥ 100 ms boyunca hiçbir görüntü öğesi (video/görsel klibi, yazı) yok → arka plan (siyah) görünür. Hiç görüntü öğesi olmayan (videosuz) projede bildirilmez |
| `monotone` | warning | En az 5 klipten fazlasının (> %60) süresi aynı (±250 ms) → kesme ritmi tekdüze |
| `pulse_in_silence` | info | Darbe efekti müziğin ≥ 2 sn sessiz olduğu yerde başlıyor (yalnız önbellekte analiz varsa) |
| `short_clip` | warning | (G86) 3 kareden kısa klip: bölme/kırpma artığı (göz kırpması, seste "çıt") |

**Render'lı** (varsayılan; projeyi ≤ 480p geçici dosyaya dışa aktarır — `RenderService.Export` + `FrameTap`; geçici dosya her durumda silinir):

| kind | severity | Kural |
|---|---|---|
| `first_frame_black` | **error** | İlk karenin ortalama parlaklığı < 8/255 ya da çeşitliliği (std) < 3 (siyah / düz renk): paylaşım kapağı boş çıkar |
| `last_frame_black` | warning | Son kare için aynı kural |
| `black_span` | warning | (G86) Ortada > 2 kare süren siyah (ortalama parlaklık < 8/255). İlk/son kareye değen dizi, klipsiz boşluk (`gap`) ve ölçülen flaşın karanlık yarıları ayrıca yazılmaz; aynı aralık için `frozen_frame` de yazılmaz. `endMs` alanı vardır |
| `flash_measured` | warning | (G86) Piksellerden ölçülen: 1 saniyede > 3 flaş, karenin > %25'inde (aşağıda). **Resmî uygunluk testi değildir.** `endMs` alanı vardır |
| `flash_red` | warning | (G86) Aynı kural, doygun kırmızı geçişlerle. Aynı dönemde `flash_measured` ayrıca yazılmaz |
| `long_silence` | info | (G86) Müzikli projede (sesi açık, ≥ 10 sn'lik bir ses medyasının klibi var) çıktı sesinde > 5 sn iç sessizlik (baştaki/sondaki sayılmaz) |
| `frozen_frame` | warning | 10 kare/sn örnekte gri kare farkı ≈ 0 olan aralık > 600 ms (son 1 sn hariç) |
| `output_loudness` | info | Çıktı sesi −14 LUFS ±2 dışında |
| `true_peak` | warning | Çıktının gerçek tepesi > −1 dBTP (kırpma riski) |
| `render_failed` | error | Proje çizilemedi; render kontrolleri yapılamadı |

Ölçülen flaş varken aynı ana denk gelen `flash_rate` (efekt başlangıcı sayımı) rapordan düşer: aynı sorun bir kez söylenir (`--fast` ölçmez, `flash_rate` kalır).

### Flaş ölçümü (G86, `FlashMeter`) — "ekranın büyük kısmı saniyede 3'ten çok yanıp sönüyor mu"
Render kontrolünün karesi 32×18 küçük kareye bölünür ve her karenin **doğrusal ışığı** (sRGB baytı değil, ekrandan göze giden ışık) izlenir.
Bir karede ışık 0,10'dan fazla açılır ya da kararırsa (ve koyu taraf 0,80'in altındaysa) bu bir **geçiş**tir. Son 100 ms'de bir yöne NET olarak (açılanlar − kararanlar) ekranın %25'inden fazlası geçiş yaptıysa
ekran geneli bir geçiş sayılır; karşıt iki geçiş = **1 flaş**; herhangi bir 1 saniyelik pencerede **3'ten fazla** flaş bulgudur. Kırmızıda parlaklık yerine "doygun kırmızılık" `(R−G−B)·320` (fark > 20, `R/(R+G+B) ≥ 0,8`) izlenir.
Ölçülen örnekler (EngineSandbox): 2 ve 3 Hz tam ekran geçer; 5 Hz tam ekran ve kırmızı yakalanır; 5 Hz %10 alan geçer; %35 alan yakalanır.
**Sınırlar:** "net" şartı sarsıntı/kaydırmanın flaş sanılmasını önler; bedeli, ekranın iki yarısı zıt fazda yanıp sönerse de sayılmaz. İzleme uzaklığı, küçük alan istisnası ve çizgi/desen riski hesaplanmaz. Resmî uygunluk testi (ör. Harding) yerine geçmez.

## 3b. Kesim–vuruş raporu (G86, `vfxcli beats <proje> --cuts`, MCP `beats cuts:true`)
Kesme = görünür video izindeki bitişik klip çifti (`snapCutsToBeats` ile aynı tanım); anı sağdaki klibin başı. Her kesme en yakın vuruşla ölçülür: `deviationMs = kesme − vuruş` (artı: geç, eksi: erken).
Çıktı `beats` raporunun kalıbındadır (`ok, source, timeBase, totalBeats, count, warnings`) + `thresholdMs` (70), `cutCount`, `outsideMusic` (ilk/son vuruştan bir vuruş aralığından uzakta kalan, ölçülmeyen kesme),
`onBeatCount`, `onBeatRatio`, `medianMs` (işaretli), `medianAbsMs`, `cuts[{atMs, beatMs, deviationMs}]`, `worst` (mutlak sapması en büyük 5), `note`. `--every 4` / `--accents-only` hangi vuruşlara bakılacağını seçer.

## 3c. Klip an puanı (G86, `vfxcli analyze <video> --score`, MCP `analyze score:true`)
Saniyede **5 örnek**, uzun kenarı 160 piksel gri kare. Her örnekte:
- `sharpness` — Laplacian varyansı: her pikselden komşuları çıkarılır, keskin kenar çoksa sayı büyür; bulanık ya da düz karede küçülür.
- `exposure` (0–1) — ortalama parlaklık ortaya yakınsa 1; kapkara ya da patlamış piksel oranı kadar düşer. Siyah ve beyaz kare 0.
- `motion`, `dx`, `dy` — önceki örneğe göre kayma (küçük kare pikseli): kare 4×3 bloğa bölünür, her blok önceki karede aranır (blok eşleme).
- `score` (0–1) = `exposure × sharpness / (sharpness + 200)`.
- `accelPeakMs`, `accelPeak` — hareketin en sert değiştiği an (eksi = ani duruş, artı = ani başlama): "vuruş anı" adayı. Yoksa alan yazılmaz.

`analysis.json`'da isteğe bağlı `clipScore` bölümüne kendi `version` alanıyla yazılır; bölümü olmayan eski dosyalar geçerlidir, sürüm değişirse yalnız puanlar yeniden hesaplanır. Zamanlar **kaynak** zamanıdır. `analyze` çıktısında özet: en iyi 5 an + ivme tepesi.
Sınırlar: anlamı bilmez (gol, gülümseme); sahne kesmesi de "ani hareket değişimi" gibi görünebilir; 24 pikselden (küçük karede) büyük kayma ölçülemez.

## 4. `moments` (C47 ilk parça)
En önemli N an: en güçlü accent vuruşlar, en büyük sahne kesmeleri, en yüksek ses anı, efekt başlangıçları. Öncelik: accent vuruş > en yüksek ses > sahne kesmesi > efekt başlangıcı; 250 ms'den yakın anlar birleşir (nedenler toplanır).
`{atMs, reasons[]}` listesi; `--sheet` / `sheet:true` ile aynı anlar contact sheet (tek PNG) olur.

## 5. Sınırlar (dürüst liste)
- **Gerçek müzikte:** testler sentetik seslerle yapıldı (tık izi + G73'ün 8 üretilmiş parçası, aşağıda); canlı kayıt, rubato (esneyen tempo), yavaş girişli yaylı/ambiyans müzikte vuruşlar yanlış olabilir.
  `confidence` bunun için var: < 0,3 ise `vfxcli beats --place` durur (`LOW_CONFIDENCE`; `--min-confidence 0` ile zorlanır).
- `bpm` **tek sayıdır**. Ani tempo değişimi bölüm bölüm ızgarayla yakalanır (yukarıda), ama: 8 sn'den kısa bölüm, başı ve sonu aynı tempoda olan A-B-A parçası,
  %4'ten küçük ya da tam yarım/çift tempo değişimi ve yavaş yavaş hızlanan (kademesiz) tempo bölünmez; o durumda ızgara kayabilir. ±2 vuruş içinde onset bulunmayan bölgelerin vuruşları atılır
  (bu yüzden son vuruştan ya da sessiz bölümün sınırından sonra/önce 1–2 fazladan vuruş görülebilir).
- Yarım/çift tempo (60 ↔ 120 ↔ 240) karışabilir; 60–200 BPM aralığı ve 120 önceliği bunu azaltır, tamamen çözmez. Yanlış tempo `setTempo` ile elle düzeltilir (aşağıda).
- Davulsuz ve seyrek müzikte (her 1,7 sn'de bir piyano akoru) vuruş bulunamaz: sonuç boş, güven 0 ve uyarı verilir.
- Downbeat: yalnız 4/4 varsayımı (3/4 valste yanlış faz seçilir).
- `silence`, kısık konuşma/ambiyansı sessizlik sayabilir (eşiği `--threshold-db` ile ayarlayın).
- Ses yüksekliği ve sessizlik **kaynak sesi** içindir (efektler sesi değiştirmez ama ses karıştırıcı/ses düzeyi ayarı bunu etkiler): çıktı sesi için render'lı `lint` bakar.
- Lint `frozen_frame`, bilerek durağan (fotoğraf) bölümleri de bildirir; son 1 sn hariç tutulur. İlk kare siyah açılışlı (fade-in) videoyu da `error` sayar (kural böyle: kapak boş çıkar).
- Analiz bir kez yapılır ve önbelleğe alınır; ffmpeg yoksa (kurulum: `winget install Gyan.FFmpeg`) analiz yapılamaz.

## T5-1: kodla üretilen müzikte analiz tahmin edilmez
`synth.kind` `phonk`/`trap` olan medyanın `analysis.json`'ı aynı biçimdedir, ama vuruşlar (`downbeat` = her 4. vuruş), `bpm`, `confidence` = 1,
`structure` (intro/build/drop/break/drop/outro) ve drop anları (`accent` = drop'un ilk vuruşu) **besteden** yazılır; `onsets` çalınan notalardır.
`levels`, `loudness`, `silences` üretilen sesten ölçülür. `force` ile bile ffmpeg çalışmaz.
Bu analizler `"exact": true` alanını taşır (yalnız bunlarda yazılır): WAV tek dosya olarak `analyze --force` edilse de ses dosyası
değişmedikçe üstüne tahmin yazılmaz.

Karşılaştırma (30 sn, 140 BPM; var olan vuruş bulucu aynı WAV'da, 3 tohum): phonk'ta aynı ızgarayı bulur (70 gerçek vuruşun 70'i ≤ 20 ms;
170 BPM gibi uç tempoda yarım tempo bulabilir). Trap'ta (yarım tempolu, senkoplu davul) güvenilir değildir (3 tohumdan 2'sinde yanlış tempo,
üçünde de güven < 0,3; G99'dan önceki ölçüm). Bu yüzden kesin bilgi doğrudan yazılır.

## G99: elle tempo (`setTempo`) analizin üstüne konur
Elle verilen tempo `analysis.json`'a **yazılmaz**; projede, medyanın `tempo` alanında durur ([PROJE_BICIMI.md](PROJE_BICIMI.md) "G99"). Analizi okuyan her yol `ManualTempo.Apply`'dan geçer ve düzeltilmiş kopyayı görür:
- `beats`: `firstBeatMs`'ten başlayıp `60000 / bpm` ms'de bir, eşit aralıklı (onsete yapıştırılmaz); son onsetten 2 vuruş sonrasına kadar. İlk vuruş ölçü başıdır, ölçü 4 vuruş.
- Güç: vuruş anındaki onset (0,70), ses düzeyi (0,20) ve bas (0,10). `confidence` = 1. Bölüm ve drop'lar yeni ölçü başlarına göre yeniden bulunur (üretilen müzikte besteden gelenler kalır).
- `analyze` raporunda medyaya `manualTempo {bpm, firstBeatMs, detectedBpm}` eklenir.

**Başlangıç verilmezse** motor onsetlere en iyi oturanı bulur. Puan vuruşa, 2 ve 4 vuruşluk düzene bakar; iki yer berabereyse (%5) otomatik vuruşların tuttuğu seçilir, %10'dan yakın ikinci yer `alternativeFirstBeatMs`'te söylenir.
Yazılan BPM en çok binde 5 düzeltilir (139,9 → 140), çünkü yuvarlama uzun parçada birikir. 35 parçada tam, binde 3 yanlış ve yarım BPM verildi (105 deneme): ortalama sapma hepsinde 3 ms'nin altında.
