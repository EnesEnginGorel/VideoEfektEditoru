# Ticari yön — başmühendis özeti ve önerisi (2026-12-06)

> Kaynak: 5 Sonnet araştırması aynı klasörde: A mobil teknoloji · B pazar/gelir · C lisans/hukuk/vergi · D yapay zekâ özellikleri · E kod taşınabilirliği.
> Raporlardaki rakamların çoğu **tahmin**; araştırmacılar birçok resmî sayfayı okuyamadı (her raporun "doğrulanamadı" listesi var). Hukuki/mali tavsiye değildir.

## 1. Kısa cevap
- **Para kazanmak mümkün, ama reklamla büyük para geç ve ancak çok kullanıcıyla gelir.** Tahmine göre:
  - 10 bin günlük aktif kullanıcı (DAU) ≈ ayda 1–6 bin dolar.
  - Tam zamanlı gelir için ≈ 50–100 bin günlük kullanıcı gerekir.
  - İlk hedef "yan gelir" olmalı.
- **Telefon sürümü bugünkü uygulamanın taşınması değil, büyük ölçüde yeni bir uygulama.** Değerli kısımlar korunur: 128 efekt dosyası (.sksl), proje biçimi ve belgeleri, vuruş bulma algoritması, testlerin beklenen verileri. Yeniden yazılacaklar: arayüz (40 bin satır WinForms), video katmanı (ffmpeg süreçleri telefonda yok), GPU bağlamı.
- **"Telefona uyumlu yapmamamız kötü oldu" mu?** Hayır. Okul şartı WinForms ve SQL Server'dı, o yüzden masaüstü doğru başlangıçtı. Asıl iyi haber şu: motor (Engine/Effects/Video) zaten giriş ve veritabanından tamamen ayrı (E §8). Bu ayrım taşımayı mümkün kılıyor.

## 2. Hangi niş? (B + D)
| Niş | Reklam modeline uygun mu | Teknik zorluk | Bizdeki hazırlık | Karar |
|---|---|---|---|---|
| **Müziğe senkron otomatik edit** (video + müzik → hazır edit) | **Evet**: geniş, genç, reklama toleranslı kitle | Orta (%90 kural tabanlı) | Vuruş bulma, efektler, geçişler, hız rampası, darbe karesi hazır | **Ana ürün** |
| **Hareketli altyazı** (kelime vurgulu, çevrimdışı) | Evet, kanca olarak | Kolay–orta (whisper.cpp) | Kelime kelime altyazı hazır | **Yan özellik** |
| **Sessizlik kesme** | Kısmen | Kolay (Silero VAD) | Enerji tabanlı kesme hazır | **Ücretsiz araç**, altyazıyla birlikte |
| **"ıı/um" kesme** | **Hayır**: profesyonel YouTuber reklam değil araç parası öder (Recut ~$149 tek seferlik, Descript ~$16/ay) | İngilizce orta, **Türkçe zor**: hazır model ya da veri yok, kendi modelini eğitmek gerekir | Yok | **İkinci aşama**, belki ayrı ücretli masaüstü sürümü |
| **Podcast → Shorts** | Orta | Orta–zor (bulut LLM maliyeti var) | Yok | **Sonra** |
| **Yapay zekâyla konuşarak edit** | — | Var (MCP) | Hazır | Demo kozu, ürün değil (şimdilik) |

**Senin sevdiğin "ıı" kesme fikri hakkında dürüst görüşüm:** İyi fikir, ama reklamla para kazandırmaz ve Türkçesi zor. Bu iş YouTuber'ın bilgisayarında yapılır; yani şu anki **masaüstü** uygulamamıza daha çok yakışıyor. Önerim: telefon = otomatik edit (reklam), masaüstü = sessizlik/"ıı" kesici (tek seferlik ücret). İkisini aynı anda yapmayalım; önce talep testi hangisinin tuttuğunu söylesin (§5).

## 3. Telefon için teknoloji (A + E) — iki aday var, araştırmacılar ayrıştı
| | **A: React Native + react-native-skia** | **B: C# .NET 8 (Android/iOS) + SkiaSharp** |
|---|---|---|
| Efektler (.sksl) | Aynı SkSL dili → büyük olasılıkla aynen | Aynen |
| Motor (Engine ~10 bin satır komut/model + 3,5 bin efekt motoru) | **TypeScript'e yeniden yazılır** (PROJE_BICIMI.md iyi bir şartname) | **Büyük ölçüde korunur** (C# 7.3 .NET 8'de derlenir) |
| Video çözme/kodlama | Resmî yol yok; `react-native-skia-video` "kararsız beta", seste eksik → **en büyük risk** | Android/iOS'un kendi API'leri (MediaCodec, AVFoundation) C#'tan doğrudan çağrılabilir; yine de kendimiz yazarız |
| Arayüz, reklam, yapay zekâ kütüphaneleri | Zengin (AdMob, whisper.rn hazır) | Daha zayıf (MAUI/Avalonia mobil arayüzü, AdMob bağlaması daha az olgun) |
| Senin öğrenmen | Yeni dil (TypeScript) | Bildiğin dil (C#) |

**BM önerisi: karar vermeden önce ölç.** Kural da bu: bilmediğini tahmin gibi söyleme. 1–2 haftalık **teknik deney (spike)** yapılır. Orta seviye bir Android telefonda aynı test iki yığında da koşulur:
- videoyu oku,
- `gaussblur` (çok geçişli) + `LinearBlend` uygula,
- 1080p30 H.264 + ses olarak dışa aktar,
- ms/kare ölç ve gözle kontrol et.

Hangisi geçerse o seçilir. Benim ön tahminim: video dışa aktarma yolu C#/.NET'te daha güvenilir, arayüz ve reklam tarafı React Native'de daha kolay. Deney bunu netleştirir. Flutter (128 dosyayı GLSL'e çevirmek gerekir) ve iki ayrı yerel uygulama (Kotlin + Swift) önerilmez. **Önce yalnız Android**, iOS sonra. Mac olmadan iOS derlenemez, Apple hesabı da yıllık ücretli.

## 4. Okul sürümü ile ticari sürüm nasıl ayrılır
- **Klasör kopyalamayalım; git ile ayıralım.** Sıra şöyle:
  1. Okul teslim edilince `okul-teslim` etiketi atılır. Bu depo hocanın sürümü olarak kalır, yalnız hocanın istediği düzeltmeler girer.
  2. Ticari iş **yeni, özel bir depoda** başlar. Bu depo bugünkü deponun klonudur, geçmişiyle birlikte. Giriş, SQL Server, BLL/DAL ve okul formları orada silinir; kalan çekirdek Engine + Effects + Video + biçim belgeleri + .sksl dosyalarıdır.
  3. Geçmişin korunması, kodun ne zaman ve kim tarafından yazıldığını da kanıtlar.
- **Teslime kadar** bu depoda kalan dalgalar iki tarafa da yarayan işlere kaydırılır:
  - (a) **Medya soyutlaması:** `IFrameSource`, `IFrameSink`, `IMediaProbe` arayüzleri. ffmpeg bunların bir uygulaması olur, telefonda MediaCodec başka bir uygulaması (E engel 1).
  - (b) Sessizlik ve LUFS'u ffmpeg filtresinden saf C#'a taşımak.
  - (c) Medya yollarını göreli yapmak.
  - (d) **İngilizce dil desteği (C68), şimdi zorunlu.** "Teslimden sonra" yerine öne alınır. Çekirdekte ≈ 2.500, arayüzde ≈ 2.000 Türkçe dize var. Hata kodları zaten var, dize tablosu kurulur.
  - (e) Sentetik müzik senaryolarını WAV + beklenen vuruş JSON'u olarak dışa vermek.
  Bunlar okul projesine de zarar vermez, hatta mimari puanı artırır. Motion grafik (D11) ve görünüm (D12) dalgaları ticari nişe az katkı veriyor; küçültülmeleri önerilir.
- **Ticari sürümde masaüstü ne olur?** Giriş ve SQL kaldırılınca, ayarlar ve presetler yerel JSON'a geçince, bugünkü editör de satılabilir bir Windows aracına dönüşebilir: sessizlik/"ıı" kesici ya da efekt editörü. Ama aynı anda iki ürün yapmayalım (§5).

## 5. Önerilen sıra
1. **Şimdi, kod yazmadan, 2–3 hafta talep testi** (B §5):
   - Bugünkü editörle 5–10 vuruşa senkron edit demosu (anime/futbol/oyun) ve 2–3 "önce/sonra" sessizlik kesme demosu üretilir.
   - TikTok, Shorts ve X'te paylaşılır; basit bir bekleme listesi sayfası açılır.
   - Ölçü: izlenme, kayıt, "bunu istiyorum" yorumları. Hangi niş tutarsa ürün o olur.
2. **Paralel olarak:** okul dalgaları yukarıdaki (a)–(e) işleriyle sürer; teknik deney (§3) yapılır.
3. **Okul teslimi → `okul-teslim` etiketi → ticari depo.**
4. **Telefon MVP'si** (yalnız Android):
   - video + müzik seçimi,
   - otomatik vuruş bulma,
   - 5–10 tek dokunuşluk stil (efekt + geçiş + hız rampası),
   - önizleme ve 1080p dışa aktarma,
   - filigran (ödüllü reklamla kaldırılır) ve dışa aktarma sonrası geçiş reklamı,
   - tek seferlik "reklamsız" satın alma (~$4–6, tahmin),
   - çevrimdışı hareketli altyazı,
   - paylaşma.
5. Sonra: sessizlik/"ıı" kesme (önce İngilizce; Türkçe için kendi küçük modelimiz, kendi verimizle), iOS, podcast → Shorts.

## 6. Başlamadan önce kırmızı bayraklar ve yapılacaklar (C)
- **ffmpeg:** GPL derlemeyi uygulamaya **paketleme**. Telefonda platform kodlayıcı kullanılır (MediaCodec/VideoToolbox, H.264 + AAC); patent ve lisans açısından en temiz yol bu.
- **Modeller:** CrisperWhisper ve PodcastFillers **ticari kullanıma kapalı**, kullanılamaz. Silero VAD'ın lisansı çelişkili görünüyor, LICENSE dosyası doğrulanmadan gömülmez. Whisper ve whisper.cpp MIT; bu da doğrulanacak.
- **Müzik:** Uygulamanın içine telifli müzik koyma. Kullanıcı kendi müziğini seçer; telifsiz müzik ancak lisansı belgeliyse sunulur.
- **Reklam ve gizlilik:**
  - Play'de hedef kitle "çocuk" işaretlenmez (13+ ya da 16+), yoksa Families kuralları reklamı kısıtlar.
  - AB/İngiltere için UMP onayı zorunlu.
  - Gizlilik politikası, KVKK metni ve Play Data Safety formu hazırlanır.
- **Vergi:** GVK mükerrer 20/B "mobil uygulama geliştiriciliği istisnası" var. Bilinen koşullar:
  - Türkiye'de banka hesabı,
  - bankada %15 stopaj,
  - 2026 sınırı ≈ 5,3 milyon TL (resmî metinden doğrulanmadı),
  - mükellefiyet ya da istisna kaydı **gelir gelmeden önce** yapılır.
  - AdMob gelirinin bu kapsama girip girmediği belirsiz → **bir mali müşavire (SMMM) sor.**
- **Play hesabı:** kişisel hesapta yayından önce 12 test kullanıcısıyla 14 gün kapalı test gerekiyor.
- **Uygulama adı:** marka sorgusu yapılmalı.
- **Lisans ekranı:** açık kaynak lisans ekranı hazırlanmalı (shaders.com MIT atfı dahil).

## 6b. Ürün vizyonu (öğrenci, 2026-12-06) + BM önerileri
**Öğrencinin çerçevesi:**
- Telefon sürümü PC'deki her şeyi içermek zorunda değil. Odak edit kitlesi (futbol, anime, oyun).
- Efektler tek tek ayıklanacak: mobile uygun / geliştirilmeli / mobilde yok. Mobil optimizasyon yapılacak.
- Bu kitleye özgü efektler ve otomatik sistem olacak.
- **Müziğe uygunluk çok önemli** ("editin yarısı müzik").
- Kodla üretilen telifsiz müzik: iyi olursa kullanıcı kullanır, videosundan para kazanırken telif sorunu yaşamaz.
- Ses efektleri.
- **Özgürlük:** Alight Motion ve düğüm editörlerinin sevilme nedeni, uğraşarak çok iş çıkarabilmek.
- Teknoloji "hoca için kolay" diye değil, ürün için en iyisi diye seçilecek.

**BM önerileri:**
1. **(2026-12-08 öğrenci kararı: önce telefona uygun normal editör; otomatik mod sonra (M3), çünkü yapması ve güzel olması zor. Yerine yarı otomatik yardımcılar: vuruş işaretleri + yapışma, kombolar, SFX.)** Eski öneri: **İki mod, tek motor.** *Otomatik mod*: müzik + klipler → stil seç → hazır edit (edit yapmayı sevmeyenler için; reklam geliri buradan). *Pro mod*: katmanlar, keyframe, maske, efekt yığını. Bizde motor olarak hepsi var; telefon arayüzü sonra gelir.
2. **Müzik-önce otomatik edit.** Vuruş bulmanın üstüne müzik yapısı eklenir: giriş, yükseliş, **drop**, bölümler, enerji eğrisi. Edit yoğunluğu bu eğriyi izler. En iyi klip drop'a konur; klip seçimi hareket ve keskinlik puanıyla yapılır. Stil = kural JSON'u (D raporu: ~%90'ı kural tabanlı).
3. **Kodla üretilen müzik.** Dürüst değerlendirme:
   - Bugünkü sentetik müzik (G73) test kalitesinde.
   - Edit kitlesi çoğu zaman *trend olan şarkıyı* ister; onunla yarışmak zor.
   - Bizim gerçek kozlarımız: (a) **telif güvenliği**: YouTube Content ID ya da TikTok'ta sessize alınma yok; (b) **vuruşlar ve drop kesin bilinir**, çünkü müziği biz ürettik → senkron kusursuz; (c) tohumla sonsuz sayıda benzersiz parça.
   - Öneri: önce **phonk/drift** (kalıp ağırlıklı, döngü tabanlı, edit kitlesinin favorisi) ve trap/EDM türleri.
   - Saf sentez yerine **CC0 lisanslı örnek ses (sample) + kodla düzenleme** kalitesi daha yüksek olur. Lisans kaydı tutulur.
   - Öğrenci "kulak" olarak her türü dinleyip onaylar.
4. **Ses efektleri kodla.** Hepsi gürültü + filtre + zarf ile üretilebilir: whoosh, darbe, riser, bas düşüşü, glitch, deklanşör, cızırtı. Geçiş ve darbe karelerine otomatik yerleşir. EKSIKLER'deki "matematikle SFX" fikrinin zamanı geldi. Ucuz, belirlenimli, telifsiz.
5. **Kitleye özgü efekt paketleri.**
   - *Velocity*: hız rampası + hareket bulanıklığı + sarsıntı + zoom vuruşu.
   - *Anime*: darbe karesi, kontur parlaması, hız çizgileri, aura, kıvılcım, renk patlaması.
   - *Futbol*: dondur + oyuncuyu vurgula (spot ışık / çevresini karart), isim yazısı, slow-mo, renk düzeltme (CC).
   - Oyuncu ya da karakteri arka plandan ayırma (otomatik kesip çıkarma) edit kitlesinde çok popüler. Cihazdaki segmentasyon modeliyle v2 adayı (doğrulanacak).
6. **Özgürlük + paylaşım = büyüme motoru.** Alight Motion ve CapCut'ta preset/şablon *paylaşmak* viral döngü yaratır: kullanıcı edit'ini "stil linki" olarak paylaşır, başkası tek dokunuşla kendi klibine uygular. Bizim JSON proje ve paket biçimimiz buna hazır.
7. **Düğüm editörü = masaüstü "Efekt Atölyesi" (sonra).** Telefonda düğüm editörü zor ve niş. PC sürümü *yaratım aracı* olur: düğümle ya da kodla efekt ve stil yapılır, telefona paylaşılır. Böylece bugünkü masaüstü uygulamamız çöpe gitmez. İleride yaratıcıların stil satması da mümkün.
8. **Kapsam uyarısı.** Tek kişi + LLM için ilk sürüm şunlarla sınırlı tutulmalı: Otomatik mod + 10 stil + kod müziği (1–2 tür) + SFX. Pro mod, düğüm editörü, kesip çıkarma ve iOS sonraki sürümlere kalır.
9. **Teknoloji (güncelleme).** "Ürün için en iyisi" ölçütüyle telefon arayüzü, reklam ve ML kütüphaneleri ağır basıyor. Deney adayları: **React Native + Skia** (önce); dışa aktarma yolu kırık çıkarsa **Kotlin + AGSL** (Android 13+, SkSL'e yakın dil). C# motoru masaüstü yaratım aracı ve "altın referans" olarak kalır.

## 7. Öğrencinin kararı gerekenler
1. Talep testiyle mi başlıyoruz, yoksa doğrudan teknik deneyle mi? (BM önerisi: ikisi paralel, ama ürün kararı talep testinden sonra.)
2. Teknik deney için elinde hangi Android telefon var (model)?
3. Teslime kadarki dalgalar (a)–(e)'ye kaydırılsın mı? İngilizce dil desteği öne alınsın mı? D11/D12 küçültülsün mü?
4. Efekt ayıklaması için BM, 94 efekt + 25 geçişin hareketli önizlemeli, maliyetli (ms, geçiş sayısı) ve işaretlenebilir (mobil: evet / geliştir / hayır) bir galeri sayfasını hazırlasın mı?
