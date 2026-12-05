# Ticari kol: lisans, hukuk, vergi ön araştırması

Tarih: 2026-12-06. Hazırlayan: araştırmacı (avukat/mali müşavir değil). **Hukuki ve mali tavsiye değildir; ticari sürümden önce bir avukata ve serbest muhasebeci mali müşavire (SMMM) danışın.**
Etiketler: **[D]** = bu oturumda web'den okundu; **[İ]** = yalnız ikincil kaynak (blog/meslek sitesi), resmî metin görülmedi; **[H]** = hafızadan/genel bilgi, doğrulanmadı.

---

## 1. ffmpeg mobil uygulamada

- FFmpeg LGPL 2.1+; bazı isteğe bağlı parçalar GPL. GPL parçası kullanılırsa **tüm FFmpeg GPL olur**; FFmpeg "ticari/başka lisans" satmaz [D]. Kaynak: https://ffmpeg.org/legal.html
- LGPL uyum listesi (resmî): `--enable-gpl` ve `--enable-nonfree` olmadan derle, **dinamik bağla**, kullandığın sürümün birebir kaynağını + configure seçeneklerini + değişiklik farkını aynı sunucuda ver, "hakkında"da/EULA'da FFmpeg'e atıf yap, EULA'dan tersine mühendislik yasağını çıkar, **libx264 gibi GPL kütüphane kullanma** [D]. Aynı sayfa: ticari üründe patent sahipleri gelir elde edince lisans ücreti isteyebilir [D].
- **Şu anki gyan.dev "full" derlemesi GPL'dir (x264/x265 içerir).** Okul/PC sürümünü kendin dağıtmayıp kullanıcı kendi kuruyorsa risk düşük; ama **uygulamayla birlikte dağıtırsan** uygulamanın tamamı GPL gereklerine girer. Ticari pakete bu derleme **konmamalı** [H, ffmpeg.org ile tutarlı].
- **Android:** LGPL derleme + `.so` dinamik bağlama Play'de yaygın ve uygulanabilir. Sınırlama: yazılım H.264 kodlayıcısı olarak libx264 (GPL) kullanılamaz; LGPL derlemede yazılım H.264 kodlayıcı yok, donanım kodlayıcı (MediaCodec) kullanılır.
- **iOS/App Store:** LGPL + App Store uyumu **tartışmalı**; FFmpeg posta listelerinde 2009–2014 tartışmaları var, resmî bir Apple açıklaması bulunamadı [D]. Pratikte birçok uygulama LGPL FFmpeg'i dinamik framework olarak gönderiyor [H]; ama GPL derleme App Store ile uyumsuz kabul edilir [H]. Risk: hukuki görüş şart.
- **FFmpegKit:** Resmen **emekli**; ikili dosyalar kaldırıldı (6.0 → 1 Nisan 2025'e kadar, eskiler 1 Şubat 2025) [D, ikincil+README]. Güncel README: devamı "FFmpegKitNext" yalnız kaynak; topluluk çatalları var. Bundle'lar varsayılan LGPL v3, `-gpl` ikililer GPL [D]. Kaynak: https://github.com/arthenica/ffmpeg-kit . Çatalların bakım/güvenliği **doğrulanmadı**; kendi LGPL derlemeni üretmek daha güvenli.
- **ffmpeg'siz yol (öneri):** Android `MediaCodec/MediaExtractor/MediaMuxer`, iOS `AVFoundation/VideoToolbox`. Avantaj: LGPL/GPL yükümlülüğü yok, kod boyutu küçük, donanım hızlandırma, kodlayıcı patent lisansı cihaz üreticisi/platformda. Dezavantaj: filtre/geçiş için kendi GPU işleme hattın (Skia/shader) gerekir — zaten projenin yönü bu. ffmpeg'i yalnız gereken yerde (ör. ses çıkarma) LGPL olarak tut ya da hiç kullanma.

## 2. H.264 / HEVC / AAC patentleri

- Via LA AVC havuzu: ücretler değer zincirindeki role göre; **ücretsiz internet video yayını 2010'dan beri royalty'siz**, bu muafiyet diğer H.264 ürünlerini kapsamaz [D]. Kaynak: https://www.via-la.com/licensing-2/avc-h-264/ . 2026'dan yeni lisanslar için akış (streaming) ücret kademesi değişti [D, ikincil] — bu **platformlar** içindir, yerel uygulamayı değil.
- Access Advance HEVC: havuz "tüketici ürünlerindeki HEVC kod çözücü/kodlayıcı"yı kapsıyor; cihazdan ayrı satılan yazılım ve ön yüklü ücretli yazılımda royalty doğar; belirli ürünün kapsamını kendileri değerlendirir [D]. Kaynak: https://accessadvance.com/faq/
- **Çıkarım [H, avukat teyit etmeli]:** Cihazın kendi `MediaCodec/VideoToolbox` kodlayıcısını çağıran uygulama kendi codec'ini göndermediği için genellikle ayrıca havuz lisansı ödemez (lisans cihaz üreticisinde); bu Apple forumunda da bir cevap olarak görüldü ama resmî teyit değil [D, ikincil]. **Kendi kodlayıcını gömersen** (x264, x265, ffmpeg yazılım codec) uygulama "kodlayıcı ürünü" olur: patent riski ve havuz lisansı gündeme gelir; küçük gelirde bile talep olabilir. AAC (Via LA AAC havuzu) için aynı mantık; ayrıca doğrulanmadı.
- Öneri: HEVC çıktısını varsayılan yapma; H.264/AAC'yi yalnız platform kodlayıcısıyla üret.

## 3. Model ve kütüphane lisansları

| Bileşen | Lisans | Durum |
|---|---|---|
| OpenAI Whisper (kod+ağırlık) | MIT | [İ] bir lisans listesinde MIT; resmî repo okunmadı, büyük olasılıkla doğru |
| whisper.cpp, faster-whisper | MIT | [H] |
| **CrisperWhisper v1** | **CC BY-NC 4.0 (ticari DEĞİL)** | [D] HF model kartı |
| **CrisperWhisper 2.0** | Nyra Health Non-Commercial Research License; **ticari için ayrı lisans**, Pro modeller yalnız ticari lisansla; çıkarım kodu MIT | [D] https://github.com/nyrahealth/CrisperWhisper |
| Silero VAD | README/LICENSE "MIT", ama rozet alt metni "CC BY-NC 4.0" diyor: depo tutarsız | [D] https://github.com/snakers4/silero-vad — **LICENSE dosyasını ve kullanacağın sürümün etiketini doğrula**; Silero'nun STT modelleri farklı (BY-NC-SA) |
| MediaPipe | Apache 2.0 | [H] (model dosyalarının kendi lisansını ayrı kontrol et) |
| ONNX Runtime | MIT | [H] |
| TensorFlow Lite | Apache 2.0 | [H] |
| react-native-skia, SkiaSharp | MIT | [H]; Skia kendisi BSD-3 |
| Flutter | BSD-3 | [H] |
| shaders.com efektleri | MIT; yükümlülük: **telif bildirimi + lisans metni kopyalarda kalmalı** (uygulamada "açık kaynak lisansları" ekranı) | [H], projenin kendi lisans dosyasına bak |
| Google Fonts / OFL | OFL: gömüp dağıtabilirsin, **yazı tipini tek başına satamazsın**, Reserved Font Name'e uy, lisans metnini ekle | [H] |

Sonuç: **dolgu sözcüğü ("ııı", "yani") için CrisperWhisper'ı ticari üründe kullanma**; bu amaç için yaygın Whisper (MIT) + kendi sözcük listesi/zaman damgası mantığı ya da ticari lisans satın alma. Model ağırlıklarının eğitim verisi/kullanım şartlarını da (özellikle "large-v3" türevlerini) tek tek kontrol et.

**Müzik:** [H] Uygulamaya müzik koyacaksan: kendi ürettiğin (projedeki sentetik üretici bu açıdan ideal), CC0 (ör. Pixabay lisansı ticari kullanıma izin verir ama "içerik kimliği/Content ID" ve yeniden dağıtım kısıtları var), YouTube Audio Library (yalnız YouTube için koşullar), Free Music Archive CC BY (atıf), ya da lisanslı kütüphane (Epidemic Sound, Artlist: **uygulamaya gömüp yeniden dağıtma ayrı ticari lisans ister**). Her parça için lisansı arşivle. "Uygulama içinde sunulan müzik" = yeniden dağıtım; çoğu "içerik üreticisi" lisansı bunu **izin vermez**.
**Kullanıcının telifli şarkısı:** Uygulama yalnız kullanıcının içeriğini yerelde işliyorsa barındırma/yayın yapmaz; sorumluluk büyük ölçüde kullanıcıdadır [H]. Yine de: şartlarda yasak olduğunu yaz, uygulamada telifli müzik kataloğu sunma/indirme (YouTube'dan çekme) özelliği **koyma**, 5846 sayılı FSEK ve Play/App Store telif politikalarına göre şikâyet/kaldırma yolu hazırla. Dışa aktarılan videonun platformda Content ID'ye takılması kullanıcının sorunudur; bunu kullanıcıya bildir.

## 4. Reklam ve gizlilik

- **AdMob/Play ve çocuk/genç:** Uygulama hedef kitle olarak çocukları seçerse **Families politikası** devreye girer: yalnız Google Play "Families self-certified" reklam SDK'ları, yaş işleme `CHILD` + `max_ad_content_rating=G` [D]. Kaynak: https://support.google.com/admob/answer/6223431 . Karma kitlede (çocuk + yetişkin) çocuklara giden istekler için `tagForAgeTreatment` kullanılır [D]. TFUA/TFCD yerine **TFAT** önerilir [D, ikincil]. Ödüllü/isteğe bağlı reklam Families'te 5 sn sonra kapatılabilir olmalı [D, forum+Google yanıtı].
- **Karar:** Hedef kitleyi **13+ (tercihen 16+/18+)** olarak belirle; Play Console "Target audience"te 13 altı seçme. Edit topluluğunda 13–17 gerçekte çok olacak: bu yaşta COPPA yok (13 altı), ama **GDPR'da dijital onay yaşı 13–16 ülkeye göre** değişir [H]; AB'de 16 altı için kişiselleştirilmiş reklam riskli, **reklamları kişiselleştirilmemiş** yapma/yaş tespit seçeneği düşün. Google "yasal yükümlülüklerin yerine geçmez" diyor [D].
- **Ödüllü reklamla özellik açma:** AdMob/ödüllü reklamlar kullanıcı **isteğe bağlı** izleyip ödül almalı; AdMob'un rewarded sayfaları bu oturumda okunamadı **[doğrulanamadı]** — AdMob "Rewarded ads" ve "Rewarded ad best practices" sayfalarını oku. Genel kural [H]: kullanıcıyı reklama zorlama, tıklamayı teşvik etme, ödülü açıkça göster, uygulamanın temel işlevini yanıltıcı şekilde kilitleme.
- **GDPR/UMP:** EEA, UK ve İsviçre kullanıcıları için Google'ın EU User Consent Policy'si zorunlu; UMP SDK (veya sertifikalı CMP) ile onay + onayı geri çekme (privacy options form) [D]. Kaynak: https://support.google.com/admob/answer/10113207 . Onay yoksa sınırlı reklam.
- **KVKK (Türkiye):** Aydınlatma metni, açık rıza gereken yerlerde rıza, ve eşik aşılırsa VERBİS kaydı (sicil yükümlülüğü yıllık çalışan/bilanço eşiğine bağlı) [H]; bu oturumda aranan KVKK/VERBİS kaynakları gelmedi **[doğrulanamadı]** — kvkk.gov.tr'den kontrol et. Yaş doğrulama ve çocuk verisi için dikkatli ol.
- **Play Data Safety / App Store gizlilik etiketleri:** AdMob SDK reklam kimliği, cihaz bilgisi, yaklaşık konum vb. toplar; Data Safety formuna ve Apple "App Privacy"ye **yansıtılmalı**; iOS'ta ATT izni (reklam kimliği takibi için) gerekir [H]. Ayrıntıları AdMob'un "Play Data disclosure" sayfasından kopyala [doğrulanamadı bu oturumda].
- **Gizlilik politikası:** Herkese açık URL şart (Play ve App Store). İçeriğe: toplanan veri, AdMob/UMP, ses/video **cihazda işlenir, sunucuya gitmez** (öyleyse bu bir satış noktası), silme yolu, iletişim.

## 5. Okul projesinin hakları (Türkiye)

- FSEK (5846): eser sahibi eseri meydana getiren gerçek kişidir (m.1/B, m.8); kural olarak bir öğrencinin ders ödevi/projesinin eser sahibi öğrencidir. Üniversite yönergeleri farklıdır: bazıları öğrenci eserinin telifini öğrenciye bırakır (Arkın, Kadir Has örnekleri) ve üniversiteye eğitim/arşiv kullanım hakkı verir; bazıları öğrenci telifini yönerge kapsamı dışında tutar (Medipol, İstanbul Ticaret) [D, ikincil]. Linkler: https://arucad.edu.tr/wp-content/uploads/2024/12/56.-FIKRI-VE-SINAI-MULKIYET-HAKLARI-ILE-TELIF-HAKLARI-YONERGESI.pdf , https://my.khas.edu.tr/uploads/files/mevzuat/fikri-ve-sinai-mulkiyet-haklarinin-yonetimi-yonergesi.pdf
- **Risk alanları:** (a) Burs, TÜBİTAK/BAP/KOSGEB/TTO destekli proje, üniversite laboratuvarı/sunucusu/araştırma görevlisi katkısı: buluş/yazılım bildirimi ve pay yükümlülüğü doğabilir (örn. "buluşu TTO'ya bildir" maddeleri) [D, ikincil]. (b) Hocanın katkısı (fikir, kod, yönlendirme) birlikte eser sahipliği doğurabilir mi — tartışmalı, yazılı netleştir. (c) Okul teslim sürümünü açık/ücretsiz verdiysen o kod üzerindeki hak/lisans.
- **Ne sormalı / kime:** Üniversite/MYO **fikrî mülkiyet yönergesi** (Genel Sekreterlik/mevzuat sayfası) + **TTO / Proje Koordinasyon Ofisi** + dersin hocası. Sorular: (1) Ders projesinin ticari kullanımı yasak mı/izin gerekir mi? (2) Telif öğrencide mi, kurumda mı? (3) Hocanın isim/pay talebi var mı? (4) Okul altyapısı/burs kullanıldı mı? (5) Hoca "para kazan" teşviki yazılı onay sayılır mı (e-posta ile "ticarileştirmeye itirazım yoktur" teyidi al). Cevabı yazılı arşivle.
- Ticari ürünü **sıfırdan ayrı depoda** yap, okul kodunu doğrudan kopyalama; ortak kullanılacak kod varsa yazılı izin al.

## 6. Türkiye'de vergi ve ödeme alma

**GVK mükerrer m.20/B** (sosyal içerik üreticiliği + mobil cihazlar için uygulama geliştiriciliği) — resmî tebliğ: GVK Genel Tebliği Seri No:318 (Resmi Gazete 12.01.2022) https://resmigazete.gov.tr/eskiler/2022/01/20220112-4.htm [D, bağlantı bulundu, içeriği okunmadı].
- Kapsam: yalnız **gerçek kişi**; mobil uygulama geliştiricisi için "elektronik uygulama platformları"ndan (Google Play, App Store) elde edilen kazanç [İ]. Şirket (Ltd/AŞ) kapsam dışı [İ].
- Koşullar [İ, alomaliye/fatiharas özetleri]: işe başlamadan **vergi dairesinden istisna belgesi/mükellefiyet**, **Türkiye'de kurulu bankada hesap**, tüm hasılat bu hesaptan tahsil edilir, banka girişte **%15 gelir vergisi kesintisi** yapar (ek stopaj yok), hesap bilgisi (banka/şube/IBAN) 1 ay içinde vergi dairesine bildirilir, defter/fatura yükümlülüğü yok, KDV istisnası (KDVK 17/4-a) [İ]. Danıştay kararı: istisna geriye dönük işlemez, önce kayıt sonra kazanç [İ].
- **2026 yıllık sınır: 5.300.000 TL** (GVK 103 dördüncü gelir dilimi) [İ — birden çok kaynak aynı rakamı veriyor; GİB/mevzuat.gov.tr'den **doğrula**]. Aşılırsa istisna o yıl hiç uygulanmaz, tüm kazanç beyan edilir, kesilen vergi mahsup [İ].
- SGK: 5510 m.4/1-b kapsamında sigortalılık yine doğar (Bağ-Kur) [İ].
- **AdMob geliri bu istisna kapsamında mı?** **Belirsiz [doğrulanamadı].** İstisna "uygulama platformlarından" gelen kazancı sayıyor; AdMob ayrı bir reklam ağıdır. Kişisel site/e-ticaret reklam geliri istisna dışı bulunmuş özelgeler var (Malatya) [İ]. GİB'in 30 Ocak 2026 tarihli mobil uygulama özelgesi anılıyor ama **metin bulunamadı** [İ]. AdMob + yurt dışı ödeme için SMMM'den özelge/görüş al, gerekirse GİB'e özelge başvurusu.
- **GVK mükerrer m.20 (genç girişimci, sık "20/A" denir)**: 29 yaşını doldurmamış, ilk kez vergi mükellefi; 2026 için 400.000 TL kazanç istisnası, 3 yıl [İ]; 20/B ile genelde birleştirilemez, 20/B sınırı aşılırsa değerlendirilebilir (özelge) [İ]. Bağ-Kur prim desteğinin 2026'da kalktığı/kaldığı konusunda kaynaklar **çelişiyor** [İ].
- **Şahıs şirketi gerekir mi?** 20/B kullanmıyorsan (veya AdMob kapsam dışı çıkarsa) şahıs işletmesi (basit usul/gerçek usul) + KDV + defter/e-fatura yükümlülüğü gelir. Yurt dışına hizmet ihracatı için KDV istisnası şartları ayrı değerlendirilir [H].
- **Google Play / ödeme:** Satıcı hesabı için Ödeme Profili'nin ülkesi = banka hesabının ülkesi; Türkiye'nin desteklenen satıcı ülkeler listesinde olup olmadığını resmî sayfadan teyit et [D]: https://support.google.com/paymentscenter/answer/7161426?hl=tr . Google 20 Kasım 2026 duyurusu: Türkiye'de Play iş modeli değişiklikleri 31 Aralık 2026'ya kadar uygulanacak (alternatif ödeme, düşen ücret) [D]: https://blog.google/intl/tr-tr/sirket-haberleri/google-play-is-modeli-ile-ilgili-guncellemeler/ . **AdMob ödemesi için Türkiye'ye özgü kural, W-8BEN/vergi formu ve banka yöntemi: bulunamadı [doğrulanamadı].** Ayrıca gelir yabancı kaynaklı olabileceği için bankanın "döviz alış/KDV/BSMV" işlemleri SMMM ile netleştirilmeli.
- **Yaş:** 20/B'de yaş koşulu sayfalarda **görülmedi** [İ]; ama 18 yaşından küçükler Türk medeni hukuku gereği sözleşme/ticaret için velî izni ve vergi mükellefiyeti konusunda ek yükümlülükler taşır [H]; Google Play geliştirici hesabı için yaş şartını Play Console yardımından teyit et [doğrulanamadı]. Kişisel hesap açanlar için yeni hesaplarda **12 test kullanıcılı, 14 gün kapalı test** şartı var [D]: https://support.google.com/googleplay/android-developer/answer/14151465 (organizasyon hesabı muaf [D, ikincil]).

## 7. Ticari sürümden önce kontrol listesi

1. **Okul**: yönergeyi oku, TTO/hocadan yazılı "ticarileştirmeye engel yok" yazısı al; okul sürümü ile ticari depoyu ayır.
2. **Lisans envanteri**: tüm bağımlılıklar için SBOM (paket, sürüm, lisans); uygulama içi "Açık kaynak lisansları" ekranı; shaders.com MIT bildirimi; OFL fontlar; LICENSE/NOTICE dosyaları; **GPL ffmpeg çıkar**.
3. **Kodlama**: platform kodlayıcı (MediaCodec/VideoToolbox); H.264+AAC; HEVC/x264/x265 yok.
4. **AI modelleri**: Whisper (MIT) + Silero (LICENSE doğrula); CrisperWhisper'ı kullanma veya ticari lisans al; model kartları arşivle.
5. **Müzik/içerik**: yalnız kendi ürettiğin/CC0/lisanslı; lisans kanıtı sakla; kullanıcı telif şartı + şikayet yolu.
6. **Gizlilik**: gizlilik politikası URL, KVKK aydınlatma metni, UMP/CMP, Data Safety/App Privacy formları, ATT (iOS), yaş hedefi 13+/16+ ve `tagForAgeTreatment` kararı.
7. **Hesaplar**: Google Play geliştirici hesabı (ödeme profili, kapalı test 12×14), AdMob, Apple Developer (iOS aşamasında); Türkiye banka hesabı.
8. **Vergi**: SMMM ile 20/B uygulanabilirliği (özellikle AdMob), kayıt sırası (önce mükellefiyet/istisna belgesi, sonra kazanç), SGK/Bağ-Kur, banka hesabı bildirimi, yıllık sınır takibi.
9. **Marka**: uygulama adı/logo için TÜRKPATENT marka sorgusu; Play/App Store ad çakışması.
10. **Hukuk**: kullanım şartları, sorumluluk sınırlaması, açık "kullanıcı içeriği yalnız cihazında" notu; avukat incelemesi.

## Kırmızı bayraklar

- GPL ffmpeg'i (gyan.dev full) uygulamayla paketlemek.
- CrisperWhisper (v1 CC BY-NC; 2.0 non-commercial research) ticari ürüne girmesi.
- Silero VAD lisans rozeti tutarsızlığı doğrulanmadan gömülmesi.
- Hedef kitle çocuk/13 altı çıkacak şekilde Play'de işaretlenmesi (Families kuralları, reklam gelirini kısıtlar).
- Müziği uygulamaya içerik olarak gömmek (yeniden dağıtım lisansı).
- 20/B için mükellefiyet/banka hesabını kazançtan **sonra** açmak; AdMob'un kapsamda olduğunu varsaymak.
- Okul hakları netleşmeden yayın/kazanç.
- 18 altıysan sözleşme/vergi ehliyeti ve mağaza hesabı yaş koşulu.
- FFmpegKit'in eski ikililerine/doğrulanmamış çatallara bağımlılık.

## Doğrulanamayanlar (bu oturumda)

AdMob ödüllü reklam politika metni; AdMob ödemesinin Türkiye'ye özgü koşulları/vergi formu; Play geliştirici yaş şartı; KVKK/VERBİS detayı; 20/B tebliğ metni ve AdMob kapsamı (resmî GİB metni okunmadı); 2026 5.300.000 / 400.000 TL rakamlarının resmî teyidi; platform kodlayıcı için codec havuz lisansı gerekmemesi (yalnız çıkarım); Whisper/MediaPipe/ONNX/TFLite/react-native-skia/Flutter lisansları (hafıza); Apple'ın LGPL'ye resmî tutumu.

*Hukuki tavsiye değildir; avukat ve SMMM'ye danışın.*
