# RİSKLER — önceden bilinen sorunlar ve önlemleri

> Açık kaynak editörlerin (Shotcut/MLT, Kdenlive, OpenShot, Olive) yaşadığı sorunlar + bizim spike'larımız (B-001…B-005).
> Her satır: belirti → kimde görüldü → bizim önlemimiz → nerede uygulanır. Yeni sorun çıkınca buraya bir satır eklenir.
> Durum: ✅ önlendi/doğrulandı · 📌 görev promptunda · 🗓 ileriki görevde · 👀 izleniyor
> Son güncelleme: 2026-10-22

## A. Girdi videosu — en büyük risk ailesi

| # | Sorun (belirti) | Kimde görüldü | Önlemimiz | Nerede | Durum |
|---|---|---|---|---|---|
| A1 | **VFR telefon videosu:** efektler yanlış karede, ses giderek kayar (4 dk'da 1 sn+) | Shotcut, Kdenlive forumları — en sık şikâyet | Sabit fps okuma + içe aktarmada **çalışma kopyası** (K-023) | G04, G17 | 📌 |
| A2 | **Rotasyon metaverisi:** dikey telefon videosu yatay kareye ezilir. ffprobe 1280×720 der, ffmpeg 720×1280 verir | ffmpeg #515; **B-005'te doğrulandı** | `VideoInfo.Rotation` + görüntü boyutu (90/270'te en-boy takası) | G04 | 📌 |
| A3 | **Kare olmayan piksel (SAR≠1):** görüntü yanlış en-boyda | Cinelerra, ffmpeg-user | Görüntü genişliği = w·SAR; okurken `setsar=1` | G04 | 📌 |
| A4 | **HDR (HLG/PQ, 10-bit BT.2020):** renkler soluk/gri ya da aşırı doygun | Cinelerra, Shotcut (iPhone 16 Pro) | Algıla (`color_transfer`), çalışma kopyasında `zscale`+`tonemap`. **Gerçek HDR klip ile doğrulanacak** (sentetik test yetersiz kaldı) | G04 (algı), G17 | 📌 |
| A5 | **Uzun GOP:** geri sarma/kaydırma yavaş | Tüm NLE'ler → proxy | Ölçüm: GOP 300, 360p'de atlama 127 ms ve kare tam doğru (B-005). Çalışma kopyası kısa GOP (`-g` = fps/2) + ham kare önbelleği | G17, G16 | 📌 |
| A6 | Tek sayı boyut, 10-bit/garip `pix_fmt`, ses yok / çok ses akışı, `start_time ≠ 0` | genel | Çalışma kopyası hepsini tek biçime indirir: çift boyut, yuv420p 8-bit, tek AAC 48 kHz stereo, t=0 | G17 | 🗓 |
| A7 | Türkçe karakterli yol (`çekim_ğüş.mp4`) | ffprobe #8890, CliWrap | Bizde çalıştı (B-005); yine de `StandardOutput/ErrorEncoding = UTF8` açıkça | G04 | 📌 |
| A8 | Çok uzun/bozuk dosya | genel | Kareler asla toplu tutulmaz (S-004); bozuk dosyada ffmpeg stderr'i anlaşılır Türkçe hatayla | G04 | 📌 |

## B. Ses ve senkron

| # | Sorun | Kimde | Önlemimiz | Nerede | Durum |
|---|---|---|---|---|---|
| B1 | **Dışa aktarmada A/V kayması** | Shotcut forumlarında onlarca konu | Kaynak VFR (A1) + AAC "priming" (~2112 örnek ≈ 44 ms) edit-list'i kaybolursa. Çalışma kopyasından `-c:a copy`, mp4→mp4 | G04, G11 | 📌 |
| B2 | Kaymayı fark edememek | — | **Senkron testi:** t=1.000'de beyaz kare + bip; çıktıda ses başlangıcı ile kare arası ≤ 1 kare (33 ms) | G04, G11 | 📌 |
| B3 | Önizlemede ses yok (M1) | — | M1'de sessiz önizleme bilinçli. M2: ses saat ustası olur, video kare atlar (Shotcut "realtime") | M2 | 🗓 |

## C. Zaman

| # | Sorun | Kimde | Önlemimiz | Nerede | Durum |
|---|---|---|---|---|---|
| C1 | **29.97 (30000/1001) yuvarlama kayması:** saatte 3,6 sn; ms↔kare çevirisi tutmaz | W3C/WebKit tartışmaları | fps **rasyonel** saklanır (`FrameRate {Num, Den}`), `double` değil. Tek `TimeMap`: kare = ⌊ms·Num/(1000·Den)+0.5⌋ (K-024) | G04, G06 | 📌 |
| C2 | Efekt önizlemede başka, çıktıda başka karede | — | Önizleme ve çıktı aynı fps ızgarası; efekt etkinliği **kare zamanından** hesaplanır | G05 ✅, G06 | ✅ |
| C3 | Önizleme çözünürlüğü ≠ çıktı (efekt şiddeti farklı) | Shotcut: bazı filtreler önizleme ölçeğini yok sayar | `@unit px` + `uScale` (K-018), ölçüldü | G05 | ✅ |

## D. Bellek, iş parçacığı, süreç

| # | Sorun | Kimde | Önlemimiz | Nerede | Durum |
|---|---|---|---|---|---|
| D1 | **Çok iş parçacıklı önbellekte yarış → çökme** (OpenShot'un 1 numaralı çökme kaynağı: `ClearAllCache`, `SetCache`) | OpenShot 2017–2023 sürüm notları | **Tek render iş parçacığı** Skia'nın ve okuyucunun sahibi; UI yalnız bitmiş kareyi alır; belge render'a **değişmez kopya** olarak gider; paylaşılan değişebilir durum yok (K-025) | G06, G16 | 🗓 |
| D2 | **LOH parçalanması:** 1080p kare 8,3 MB; her karede `new byte[]` → GC duraksaması / OOM | .NET (Red Gate, Microsoft) | Kare tamponları yeniden kullanılır (`ReadFrame(buffer)` zaten böyle); render döngüsünde kare boyutlu `new` yok; x64 | G04 ✅, G05 ✅, G06 | 📌 |
| D3 | **Yetim ffmpeg süreçleri:** uygulama çökünce arkada ffmpeg kalır, dosya kilitli kalır | genel (Windows) | **Job Object** `KILL_ON_JOB_CLOSE`: uygulama ölünce çocuklar da ölür | G04 | 📌 |
| D4 | Skia builder dispose → `AccessViolation` | **B-003'te bulundu** | Efekt başına tek builder | G05 | ✅ |
| D5 | Önizleme önbelleği eski kareyi gösterir (parametre değişti, kare değişmedi) | genel | Önbellek yalnız **efektsiz çözülmüş kareleri** tutar; efektler her çizimde yeniden uygulanır (480p ≈ 10 ms) | G16 | 🗓 |
| D6 | WinForms GDI/Bitmap sızıntısı, titreme | genel | `SKControl` + tek yeniden kullanılan bitmap; `Invalidate` ile çizim | G16 | 🗓 |
| D7 | **WinForms'ta BOM önlemi işlemez:** konsolsuz uygulamada `Console.InputEncoding` ayarlanamaz; "Beta: UTF-8" açık makinede varsayılan kodlama BOM'lu UTF-8 olur → dışa aktarılan kareler 3 bayt kayar | **G04 incelemesi** (bu makinede 1254, sorun yok; denendi) | Önsöz (preamble) uzunluğu > 0 ise ffmpeg'e `-skip_initial_bytes <n>`; zorlanmış UTF-8 ile test | G17 | 📌 |
| D8 | **Windows güç kısma (EcoQoS) arka plan sürecini ~7 kat yavaşlatır:** penceresiz/arka plandaki tek iş parçacıklı yoğun süreç (sandbox konsolları, vfxcli, kullanıcı başka pencereye geçince dışa aktarma, ffmpeg çocukları) birkaç saniye sonra kısılır; 1080p shake 21 → 159 ms/kare. Boyuttan değil SÜREDEN bağımsız eşik gibi görünür (ilk ölçüm hızlı, sonrakiler yavaş). Yanında başka etkinlik varsa (WMI örnekleyici) kısılmaz → değişken, yanıltıcı ölçüm | **BM ölçümü B-006** (bu makine, Win11, i7-14650HX) | `SetProcessInformation(ProcessPowerThrottling, EXECUTION_SPEED, state 0)` ile süreç kısmadan çıkar (ölçüldü: sürekli 21 ms). Uygulama, vfxcli, sandbox'lar ve ffmpeg çocuk süreçleri için | G19 | ✅ (uzun koşu oranı 0,99) |

## E. Proje belgesi, geri al, kayıt

| # | Sorun | Kimde | Önlemimiz | Nerede | Durum |
|---|---|---|---|---|---|
| E1 | **Proje dosyası bozulması** kaydederken/kapatırken | Kdenlive 23.04.0 (23.04.1'de kurtarma eklendi) | **Atomik kayıt:** `.tmp`'ye yaz → doğrula → `File.Replace` + `.bak` (K-026) | G06 | 🗓 |
| E2 | Otomatik kayıt/kurtarma işe yaramıyor (0 baytlık dosyalar, kurtarma çöküyor) | Kdenlive #348674, issue 61 | Otomatik kayıt ayrı dosyaya, aynı atomik yolla; kurtarma yalnız **önerilir**, açmadan önce şema doğrulanır | M2 | 🗓 |
| E3 | **Kaydırıcı her tikte bir geri alma adımı** → bellek şişer, geri al kullanışsız | WPF, Swing, Adobe UXP | **Birleştirme:** aynı hedef + aynı özellik, art arda, ≤ 1 sn → tek adım; geçmiş sınırı 200 (K-026) | G06 | 🗓 |
| E4 | Geri al ile silinmiş nesneye dokunup çökme | Kdenlive 23.04.1 ("undo sequence close crashes") | Görüntü (snapshot) tabanlı geri al bunu yapısal olarak önler (K-020) | G06 | ✅ |
| E5 | **Eski proje dosyası yeni sürümde açılmıyor** | Olive 0.2, 0.1 dosyalarını açamıyor | `schemaVersion` + yükseltme fonksiyonu (K-021); her sürümden örnek dosya testte tutulur | G06 | 📌 |
| E6 | Medya taşındı/silindi → proje açılmıyor | genel | Belgede yol + boyut + değişme zamanı; eksikse "yeniden bağla" | M2 | 🗓 |

## F. Ortam ve dağıtım (hocanın makinesi)

| # | Sorun | Kimde | Önlemimiz | Nerede | Durum |
|---|---|---|---|---|---|
| F1 | `Unable to load DLL 'libSkiaSharp'` | Aspose forumları (net48) | x64 (K-015) + README'de VC++ Redistributable + **temiz makine denemesi** | G15 | 🗓 |
| F2 | `SkiaSharp.Views.WindowsForms` net48'de var mı (R-01) | — | 3.116.1 paketinde **net462** grubu var (nuspec, B-005) → net48'de çözülür; OpenTK 3.1 bağımlılığı gelir | G16 | ✅ |
| F3 | ffmpeg derlemesinde `zscale` yok (HDR çevrilemez) | Shotcut/Cinelerra forumları | Açılışta yetenek kontrolü (`ffmpeg -filters`); README: gyan.dev **full** build (bizde 8.1.2 full, zscale+tonemap var) | G17, G15 | 📌 |
| F4 | SQL Server adı farklı (`localhost` / `.\SQLEXPRESS`) | genel | `App.config` + README'de adım adım | G15 | 🗓 |
| F5 | Türkçe kültür (ondalık virgül, `ı`), SQL `Turkish_CI_AS` | **B-003** | CLAUDE.md tuzakları | hepsi | ✅ |

## G. Proje yönetimi

| # | Sorun | Kimde | Önlemimiz | Durum |
|---|---|---|---|---|
| G1 | **"Baştan yeniden yazma" ve tahmin kayması:** 4 hafta denen iş 1 yıl+ sürdü | Olive 0.2 ("The Rewrite") | Dikey dilim: önce uçtan uca ince yol (G06 vfxcli: video → efekt → mp4), sonra genişlet. Kapsam FIKIRLER'e (K-013) | ✅ |
| G2 | Worker arayüzü test edemiyor | — | vfxcli (K-020) | ✅ |
| G3 | Gerçek dünya videosu olmadan "çalışıyor" sanmak | genel | **Öğrenciden test klipleri** (aşağıda); her video görevi bunlarla da denenir | 👀 |
| G4 | Paralel worker'lar varken hız ölçümü yanıltır (G05: worker 100 ms, tekrar 15 ms/kare) | **Dalga 1** | Hız hedefleri başmühendis incelemesinde boş makinede yeniden ölçülür; worker ölçümü yalnız bilgi | ✅ |
| G5 | Worker arayüzü göremiyor → görünüm hataları kaçar (G01: etiketler kutuya biniyor) | **Dalga 1** | UI görevlerinde ekran dışı çizim → PNG (`DrawToBitmap`) zorunlu doğrulama adımı | 📌 |

### Öğrenciden istenen test klipleri → `C:\Proje\testdata\` (mp4'ler git'e girmez)
1. `telefon_dikey.mp4` — telefonla **dikey** çekilmiş 10–20 sn (rotasyon + büyük ihtimalle VFR)
2. `telefon_hdr.mp4` — telefonda HDR açıkken çekilmiş kısa video (iPhone: varsayılan HDR; Android: kamera ayarı). Yoksa söyle.
3. `uzun.mp4` — 2–3 dk'lık herhangi bir video (bellek ve hız)
4. `sesli_alkis.mp4` — kameraya bakarak bir kez **el çırpma** (senkronu gözle/kulakla kontrol etmek için)
