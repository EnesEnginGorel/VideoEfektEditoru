# G75 · Sessizlik bulma ve LUFS ölçümünü saf C#'a taşımak (Dalga T1)

| Alan | Değer |
|---|---|
| Faz / Gün | Dalga T1 (ticari/mobil hazırlık), öğrenci onayı 2026-12-06 |
| Bağımlılık | 03d2a6d (D9-2 parti 1 ✅, BM strict GEÇTİ) |
| Tahmini boyut | orta |
| Durum | 🔨 worker'da |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Önce oku
1. C:\Proje\_PLANLAMA\GOREVLER\_DALGA_T1_ORTAK.txt (ortak kurallar + BAĞLAM KURALI + dosya sahipliği). Senin satırın: "G75".
2. C:\Proje\CLAUDE.md (kurallar + tuzaklar: InvariantCulture, belirlenimlilik, System.Random yasak, büyük tampon tekrar kullanımı).
3. MyProject.Video\Analysis\FfmpegAudioFilters.cs (≈ 170 satır; tamamını okuyabilirsin): bugünkü SilenceDetector (ffmpeg silencedetect) ve LoudnessMeter (ffmpeg ebur128=peak=true).
4. MyProject.Video\Analysis\AnalysisTypes.cs (SilenceSpan, LoudnessResult, LoudnessPoint), MyProject.Video\AudioReader.cs (yalnız public üyeler: PCM nasıl okunuyor, kanal sayısı/örnek hızı seçilebiliyor mu).
5. docs\ANALIZ.md'nin sessizlik ve LUFS bölümleri (Grep -n "sessiz\|LUFS").
6. tools\Shared\SynthMusic.cs (G73 sentetik müzik: test sesi üretmek için) ve tools\VideoSandbox\Program.G45.cs içindeki sessizlik/LUFS kontrolleri (Grep -n "silence\|Loudness\|LUFS").
Aynı anda G74 (MyProject.Video\Media\ + Engine render/önizleme) çalışıyor; onun dosyalarına dokunma.

## Görev — neden
Editörü ileride telefona taşıyacağız; telefonda ffmpeg süreci yok. Vuruş bulma zaten saf C# (PCM → FFT), ama sessizlik bulma ve ses yüksekliği (LUFS)
hâlâ ffmpeg'in `silencedetect` ve `ebur128` süzgeçlerine metin olarak soruluyor. Bunları PCM örnekleri üzerinde çalışan saf C# koda taşıyoruz.
Ayrıca YouTuber'lar için "sessizlikleri kes" özelliğinin temeli bu; kendi kodumuz olunca ince ayar (pay, nefes) yapabileceğiz.

## A. Sessizlik — YENİ MyProject.Video\Analysis\PcmSilence.cs (ad önerisi)
- `List<SilenceSpan> Detect(float[] samples (ya da kanal dizileri), int sampleRate, double thresholdDb, long minMs, long? durationHintMs)`.
- ffmpeg silencedetect'in anlamına uy: genlik eşiğin (dBFS) altında kalan ve en az minMs süren aralıklar; tüm kanallar eşiğin altındaysa sessiz.
  Dosya sonuna kadar süren sessizlik durationHintMs ile kapanır (bugünkü davranış). Yorumda "eşik −35 dB kulağa ne demek" açıkla (öğrenci öğreniyor).
- Bugünkü `SilenceDetector.Detect(string path, ...)` imzası AYNEN kalır; içi: PCM'i AudioReader'dan oku → PcmSilence.Detect. Bellek: uzun dosyada bütün dosyayı tek
  float[]'a yükleme zorunluysa sınırla/parça parça işle (60 dk ses = 48 kHz × 4 bayt × 3600 ≈ 690 MB olur — parça parça işle).

## B. LUFS — YENİ MyProject.Video\Analysis\EbuR128.cs (ad önerisi)
- ITU-R BS.1770-4 / EBU R128: K-ağırlıklama (iki biquad: yüksek raf + yüksek geçiren; katsayıları örnek hızından HESAPLA, yalnız 48 kHz tablosu yazma),
  400 ms blok %75 bindirme, mutlak kapı −70 LUFS, göreli kapı −10 LU → entegre LUFS; LRA: 3 sn kısa dönem, göreli kapı −20 LU, %10–%95 yüzdelik farkı;
  gerçek tepe: 4× aşırı örnekleme (polifaz FIR) → dBTP. Kanallar: stereo ise sol + sağ ağırlık 1,0 (mono'ya indirmeden önce ölç; AudioReader kanal seçmiyorsa
  bunu raporda yaz ve en yakın doğru yolu seç).
- Seri: bugünkü gibi her saniye sonunda biten 400 ms "anlık" (momentary) değer (LoudnessPoint, 0,1 yuvarlama), Floor = −120.
- `LoudnessMeter.Measure(string path, ct)` imzası AYNEN kalır; içi saf C#. Sonuç alanları ve yuvarlamalar aynı.

## C. ffmpeg sürümleri referans olarak kalır
- Eski ffmpeg yollarını silme: `FfmpegSilenceReference` / `FfmpegLoudnessReference` gibi adlarla aynı dosyada tut (yalnız test ve karşılaştırma için).
- Sonuçlar ffmpeg'le bayt bayt aynı olmayacağı için analiz önbelleği eski değerleri taşıyabilir: önbellek anahtarı/sürümü bu değerleri kapsıyorsa
  `AudioAnalyzer.Version` 3 → 4 (yalnız bu sabit; yorumuna "4: G75 — saf C# sessizlik/LUFS" ekle). Kapsamıyorsa dokunma, raporda gerekçesini yaz.

## D. Kanıt — YENİ tools\VideoSandbox\Program.G75.cs
Test sesleri: SynthMusic senaryoları + kodla üretilen özel dosyalar (sinüs 1 kHz −20 dBFS 10 sn; −23 LUFS'a ayarlı pembe gürültü; konuşma benzeri: 2 sn ses / 0,8 sn
sessizlik / 1,5 sn ses / 0,3 sn sessizlik …; stereo dosyada yalnız sol kanalda ses; sonu sessiz biten dosya). Hepsi %TEMP%\G75 altına WAV/mp4.
Kontroller (GEÇTİ/KALDI), her biri ffmpeg referansına karşı:
1. Sessizlik: aralık sayısı aynı; her başlangıç/bitiş ±25 ms; eşik −35/−50 dB ve minMs 200/400/1000 ile.
2. LUFS: entegre ±0,3 LU; LRA ±1,0 LU; gerçek tepe ±0,5 dB; 1 kHz −20 dBFS sinüs ≈ −23,0 LUFS (±0,2; standardın kendi doğrulama sinyali — yorumla açıkla).
3. Seri: saniye başına değerler ±0,5 LU, nokta sayısı aynı.
4. Belirlenimlilik: aynı dosya iki kez → bayt bayt aynı sonuç.
5. Hız (BİLGİ, kapı değil): 60 sn stereo ses için saf C# süre vs ffmpeg süre.
6. bilerek-boz: K-ağırlıklama kapatılınca pembe gürültüde sapma > 0,3 LU çıkıyor (testin gerçekten ağırlığı ölçtüğünü kanıtla); eşik 10 dB yanlış verilince sessizlik sayısı değişiyor.
- Davranış korunur: VideoSandbox (G45 sessizlik/LUFS dahil), EngineSandbox (cutSilences / niyet komutları / lint), McpSandbox aynen GEÇTİ.
  Tolerans yüzünden bir eski kontrol kalırsa ÖNCE nedenini ölç ve raporda yaz; kontrolü gevşetmek BM onayı ister (raporda "BM'den istek").

## E. Belge
docs\ANALIZ.md sessizlik/LUFS bölümüne: artık saf C#, formül özeti (K-ağırlıklama ne yapar: insan kulağı gibi basları azaltıp 2 kHz üstünü biraz yükseltir; kapılama neden var),
ffmpeg'le ölçülen fark tablosu.

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata, yeni uyarı yok
- [ ] Varsayılan SilenceDetector.Detect / LoudnessMeter.Measure artık ffmpeg süzgeci çalıştırmıyor (yalnız PCM okumak için AudioReader); kanıtını rapora koy
- [ ] G75 kontrolleri 1–6 GEÇTİ; listelenen sandbox'lar aynen GEÇTİ
- [ ] ANALIZ.md güncellendi

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, maddeler ✅/❌, ölçülen fark tablosu (saf C# − ffmpeg), sandbox özetleri, `git status --short`,
sorunlar/tahminler, öğrenciye 3–6 cümlelik "Ne öğrendik?" (LUFS nedir, K-ağırlıklama ve kapılama gözle/kulakla ne yapar).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İnceleme: imzalar aynı mı (AnalysisCache, IntentPlanners, AnalysisReports, ProjectLint değişmeden derleniyor), bellek (uzun dosya), Version değişikliği gerekçesi, tolerans gevşetme yok.
- AudioReader hâlâ ffmpeg ile PCM çözüyor; o kısım G74'ün sonraki adımında (IAudioSource) telefona gider.

---

## WORKER RAPORU
**DURUM: BİTTİ (devam oturumu, 2026-12-08).** Kod değişmedi; derleme + tam VideoSandbox/EngineSandbox/McpSandbox koşuları yapıldı.

### Devam oturumu (2026-12-08)
- `dotnet build MyProject.sln` → **0 hata, 0 uyarı** (ilk denemede EngineSandbox.exe'yi Defender kilitlemişti, ikincisi temiz).
- **VideoSandbox** tam: 1. koşu 316 GEÇTİ + 1 KALDI = "20. İptal → Yetim ffmpeg süreci yok (önce 0, sonra 1)" — G75 dışı (Program.Import.cs:254), paralel G74c worker'ının ffmpeg'i sayıldı; 2. koşu **TÜM KONTROLLER GEÇTİ (317)**, çıkış 0. G45 sessizlik + "entegre LUFS ffmpeg ebur128'in kendi değeriyle aynı (±0,1)" dahil GEÇTİ.
- **EngineSandbox** tam: **TÜM KONTROLLER GEÇTİ (1681)**, çıkış 0. Önceki oturumdaki `JsonReaderException ... Path 'path'` **yeniden üretilemedi**: G75 JSON/yol üretmiyor (Program.G75 yalnız VideoSandbox'ta); büyük olasılıkla G74'ün o anki yarım hâli ya da eski derlenmiş exe idi. G44/G65'te `"path":"` + kaçışsız yol birleştiren satırlar var (G44:214/216/220/223/226/234, G65:132/257) ama kendi yardımcıları (WriteSrt vb.) kaçışlı döndürüyor olmalı, bugün geçiyorlar; kod değişikliği yapılmadı.
- **McpSandbox** tam: **TÜM KONTROLLER GEÇTİ (142)**, çıkış 0.
- Ölçülen fark (bu koşu, saf C# − ffmpeg):

| Dosya | Entegre (LU) | LRA (LU) | Gerçek tepe (dB) | Seri en kötü (LU) / nokta | Sessizlik (6 ayar) |
|---|---|---|---|---|---|
| sine1k_m20 | 0,0 | 0,0 | 0,0 | 0,00 / 9=9 | aynı (0 aralık) |
| pink_m23 | 0,0 | 0,0 | 0,0 | 0,00 / 19=19 | aynı (0) |
| speech | 0,0 | 0,0 | 0,0 | 0,00 / 15=15 | aynı (15), uç 0 ms |
| sol_kanal_sinus | 0,0 | 0,0 | 0,0 | 0,00 / 9=9 | aynı (0) |
| sessiz_biten | 0,0 | −0,4 | 0,0 | 0,00 / 4=4 | aynı (6) |
| net_124 (SynthMusic) | 0,0 | 0,0 | −0,1 | 0,00 / 39=39 | aynı (2) |
| drop_150 (SynthMusic) | 0,0 | −0,1 | −0,1 | 0,00 / 39=39 | aynı (4) |
| speech_mp4 | 0,0 | 0,0 | 0,0 | 0,00 / 15=15 | aynı (15) |
| sinus_mono | 0,0 | 0,0 | 0,0 | 0,00 / 9=9 | aynı (0) |

Hız (BİLGİ): 60 sn stereo, saf C# 0,60 sn (ses çözme dahil; yalnız hesap LUFS 0,29 + sessizlik 0,018 sn) vs ffmpeg süzgeçleri 0,34 sn. Standart sinyal (1 kHz −20 dBFS tek kanal) = −23,0 LUFS. bilerek-boz: K-ağırlıksız pembe gürültü −23,3 vs −23,0 (> 0,3 sapma), eşik −25 → aralık 3 → 4.
- BM'den istek: yok. (Yetim ffmpeg kontrolü paralel worker varken yanıltıcı; strict koşuda tek başına tekrar bakılmalı.)

### İlk oturum (yarım kalan) raporu

Değişen: YENİ MyProject.Video\Analysis\PcmSilence.cs, EbuR128.cs; FfmpegAudioFilters.cs (SilenceDetector/LoudnessMeter saf C#, PcmFileScan, eski yollar FfmpegSilenceReference/FfmpegLoudnessReference); AudioAnalyzer.Version 3→4; YENİ tools\VideoSandbox\Program.G75.cs; Program.cs'e tek satır (StepG75); docs\ANALIZ.md.

Maddeler: derleme ✅ (0 hata; yalnız eski LayerCommands CS0649 uyarıları) | ffmpeg süzgeci yok ✅ (G75 kontrol 7 kaynak taraması) | G75 1–6 ✅ (VFX_ONLY ile tek başına koşuldu, KALDI yok; geçici VFX_ONLY satırı geri alındı) | ANALIZ.md ✅.
**Doğrulanmadı ❌:** tam VideoSandbox (G45 dahil; komut izin sistemi tarafından reddedildi), EngineSandbox (arka planda başlatıldı, sonucu okunmadı), McpSandbox (koşulmadı). BM bunları koşmalı.

Fark (saf C# − ffmpeg, 9 dosya): entegre 0,0 LU | LRA en çok 0,4 LU | tepe en çok 0,1 dB | seri 0,0 LU, nokta sayısı aynı | sessizlik uçları 0 ms, aralık sayısı aynı. Hız (BİLGİ): 60 sn stereo, saf C# 1,3 sn (ses çözme dahil) vs ffmpeg süzgeçleri 0,6 sn.
Notlar: seri eski ffmpeg hizasını (+100 ms, 10 sn'de 9 nokta) aynen korur; mono kaynakta tepeye +3,01 dB düzeltme (ffprobe ile kanal sayısı); AudioReader 16 bit olduğundan 0 dBFS üstü AAC taşmaları kırpılır (mp4 testi −6 dB'de yapıldı); 5.1 stereoya inmiş ölçülür. Version 4: önbellek sessizlik/LUFS taşıdığı için gerekli. Eski G45 ±0,1 kontrolü ölçümde 0,0 farkla geçti ama tam koşuda doğrulanmadı.
Öğrenciye: LUFS kulağa göre ses yüksekliğidir; K-ağırlıklama baslari kısıp 2 kHz üstünü yükselterek kulağı taklit eder; kapılama sessizlik/çok kısık yerlerin ortalamayı düşürmesini engeller.

---

## BAŞMÜHENDİS İNCELEMESİ
_(BM, 2026-12-08)_ — Sonuç: ✅ onay (strict koşusu sonucu SESSION_LOG Oturum 22'de).
- Fark tablosu ffmpeg ile pratikte aynı (entegre 0,0 LU; LRA ≤ 0,4; tepe ≤ 0,1 dB; sessizlik uçları 0 ms). 1 kHz −20 dBFS → −23,0 LUFS (standart). bilerek-boz kontrolleri anlamlı.
- Version 3→4 gerekçesi doğru (önbellek sessizlik/LUFS taşıyor). AudioReader 16 bit → 0 dBFS üstü AAC taşması kırpılıyor: bilinen sınır, telefon sürümünde float PCM ile kalkar.
- Önceki JsonReaderException yeniden üretilemedi (eşzamanlı sandbox/eski exe); strict koşusu tek başına doğrulayacak.
