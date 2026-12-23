# Sunum senaryosu — 10 dakikalık gösterim

Hedef: hocaya "matematikle üretilen efektleri videoya uygulayan, kayıt sistemli, katmanlı bir uygulama" olduğunu göstermek.
Kurulum için [README.md](../README.md); efekt biçimi için [EFEKT_YAZMA.md](EFEKT_YAZMA.md).

## Sunumdan önce (hazırlık listesi)

- [ ] **Veritabanı hazır:** `Database\CreateDatabase.sql` ve `CreateEffectTables.sql` çalışmış, SQL Server hizmeti açık (uygulamayı bir kez açıp giriş yap).
- [ ] **ffmpeg kontrolü:** yeni bir PowerShell'de `ffmpeg -version` ve `ffmpeg -filters | findstr zscale` (telefon HDR videosu için `zscale` şart).
- [ ] **İki kısa klip** (5–15 sn): biri yatay (ör. 1920x1080), biri telefondan dikey (ör. 1080x1920). Önceden bir kez açıp *çalışma kopyasını* üretmiş ol (ilk açılış birkaç sn sürer, sonra önbellekten gelir).
- [ ] **Tema seçimi:** projektörde hangisi okunaklıysa onu seç (koyu genelde iyi; açık tema ana menüdeki **Görünüm** düğmesiyle). Sunumun sonunda diğerini göstereceksin.
- [ ] **Yedek çıktı:** demo betiğiyle hazır bir efektli video + 3 kare üret (aşağıda "Yedek plan").
- [ ] **Ekran çözünürlüğü ≥ 1280x800**; bildirimleri kapat; `MyProject.UI.exe`'yi derlemeden sonra yeniden başlat.
- [ ] Hesabın hazır (kayıt akışını göstermek istemiyorsan önceden oluştur) ve Presetlerim/Paketlerim boş ya da düzenli olsun.
- [ ] Bir cümlelik açılış: "Efekt = her piksel için bir fonksiyon: renk = f(konum, zaman, ayarlar). Uygulama bu formülleri videoya uygular."

## Dakika dakika akış

| Dk | Ne yapılır (tıkla) | Ekranda ne görülür | Ne söylenir |
|---|---|---|---|
| 0:00 | Uygulamayı aç → **Hesap oluştur** (ya da hazır hesapla **Giriş Yap**) | Kayıt/giriş formları, ana menü, rolün yazdığı karşılama | "Giriş sistemi hocanın kılavuzuna göre: parola politikası, PBKDF2, denetim kaydı. Buradan sonrası video efekt editörü." |
| 1:00 | **Video Editörü** → **Medya ekle** → yatay klibi seç | Çalışma kopyası hazırlanır, önizleme ve zaman çizgisi dolar | "Video önce bir çalışma kopyasına çevrilir: değişken kare hızı, telefon rotasyonu ve HDR burada düzeltilir; efekt motoru hep aynı biçimle çalışır." |
| 2:00 | Soldaki **Efektler**'den *Sarsıntı*yı zaman çizgisine sürükle; yanına *Flaş*'ı bırak; **Boşluk** ile oynat | Efekt çubukları (kategori renginde), önizlemede sarsıntı + flaş | "16 yerleşik efekt 5 kategoride. Her biri tek bir `.sksl` dosyası; zaman çizgisi katmanlı, çubuğu sürükleyerek kaydırır, sağ kenarından uzatırsın." |
| 3:00 | Sağda **Parametreler**: *Genlik*i değiştir; **Zarf** grafiğinde *Sönüm*ü uzat | Kaydırıcı oynarken önizleme anında değişir; zarf eğrisi çizilir | "`uEnv`: efektin **ne zaman ne kadar güçlü** olduğu. Dalga × zarf: shader dalgayı yazar, zarf gücü zamana yayar." |
| 4:00 | **Preset olarak kaydet…** → ad yaz → **Kaydet** → **Presetler** sekmesi | Preset kartı; üstüne gelince küçük önizleme oynar | "Ayarlanmış efekt = preset. Veritabanında, kullanıcıya ait (sahiplik serviste ve SQL'de denetlenir)." |
| 5:00 | Ana menüden **Paketlerim** → **Yeni** → *shake + flash + shake* presetlerini **Öğe ekle** ile ekle, gecikmeleri ver → **Kaydet** | Zaman şeridinde öğelerin sırası ve toplam süre | "Paket = zamanlamalı preset dizisi; tek darbeyi birkaç efektle kurmak için." |
| 5:45 | Editörde **Paketler** sekmesi → paketi zaman çizgisine bırak → **Geri Al** (Ctrl+Z) | Üç efekt bir hamlede yerleşir; tek Geri Al hepsini kaldırır | "Paket yerleştirme tek komuttur; geri al komut yığınından gelir, form iş mantığı içermez." |
| 6:30 | **Dışa Aktar…** (Ctrl+E) → 720p, *Sesi dahil et* → **Başlat**; ilerlerken **İptal**'i göster, sonra yeniden başlat | İlerleme çubuğu, kare/sn, kalan süre | "Önizleme ve çıktı aynı çizim kodundan geçer. İptal edersen yarım dosya silinir." Bitince "Klasörde göster". |
| 7:30 | **+ Yeni efekt…** → şablonu aç → bir satırı boz (ör. `undefinedThing` yaz) → **Derle (F5)** | Hata listesinde **satır numarası** + mesaj, kırmızı "hatalı" hapı | "Hata satırı kendi dosyanın satırı. Düzeltince derlenir ve 1080p için **ağırlık tahmini** (hafif/orta/ağır) çıkar." Düzelt → **Derle** → **Kaydet (Ctrl+S)**. |
| 9:00 | Ana menü **Görünüm** (ya da editördeki tema düğmesi) → açık temaya geç | Tüm açık pencereler yeniden boyanır | "Tüm renkler tek bir temadan okunur; formlarda sabit renk yok." |
| 9:30 | (Bonus) PowerShell: `vfxcli` ile aynı işi göster | Komut çıktıları, `describe` özeti | "Aynı komutlar komut satırından da çalışır; yapay zekâ araçları için JSON çıktı verir." Örnek aşağıda. |

Zaman kalırsa/gerekirse: dikey telefon klibini aç ("Kare boyutu döndürülmüş boyuttan alınır"), kütüphanedeki arama kutusuna `glitch` yaz, `check.ps1` çıktısını göster.

### Bonus: vfxcli ile aynı iş (≈ 30 sn)

```powershell
$vfx = ".\tools\vfxcli\bin\Debug\net48\vfxcli.exe"
& $vfx new demo.vfxproj klip.mp4 --force
'[{"command":"addEffect","args":{"effect":"shake","startMs":1000}},{"command":"addEffect","args":{"effect":"flash","startMs":1000}}]' | Set-Content komut.json -Encoding ASCII
& $vfx apply demo.vfxproj komut.json
& $vfx describe demo.vfxproj
& $vfx frame demo.vfxproj --at 1033 --out kare.png
```

Ya da hazır betik: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\demo\demo_hazirla.ps1 -Video klip.mp4` (yedek çıktıyı da bu üretir).

## Hocanın sorabileceği sorular

1. **Mimari neden katmanlı?** `Entities ← Helpers ← DAL ← BLL ← UI`: arayüz veritabanını görmez, yalnız BLL'yi çağırır; iş kuralları (sahiplik, yetki, denetim) tek yerde durur. Efekt/video/render kısmı (`Effects`, `Video`, `Engine`) veritabanını bilmediği için konsolda ve komut satırından da test edilir.
2. **SQL enjeksiyonu nasıl önlendi?** Tüm sorgular `DbConnectionFactory` bağlantısı ve `SqlParameter` ile yazılır; kullanıcı girdisi sorguya string olarak eklenmez. Arama (`LIKE`) için özel karakterler ayrıca kaçışlanır: `[`, `%`, `_` köşeli paranteze alınır (`MyProject.DAL\SqlLike.cs`), böylece "%50" araması joker değil düz metin olur.
3. **Bir kullanıcı başkasının preset/paketini görebilir mi?** Hayır. Her BLL metodu oturumdaki `UserId`'yi alır (`LibraryHelper.RequireUserId`), başkasının kaydı "bulunamadı" döner; ayrıca SQL'de yazma/silme `WHERE UserId = @UserId` ile korunur — savunma iki katmanlı.
4. **Parolalar nasıl saklanıyor?** Düz metin yok: PBKDF2 (`Rfc2898DeriveBytes`, SHA-256), 100.000 yineleme, her kullanıcıya 16 baytlık rastgele salt, doğrulamada sabit zamanlı karşılaştırma. Parola politikası ve son parolaların tekrar kullanılmaması da var (hocanın `PasswordHasher` ve `PasswordPolicyValidator` sınıfları). Sıfırlama belirteci veritabanında yalnız özet olarak, süreli ve tek kullanımlıktır.
5. **Denetim kaydı ne tutuyor?** `AuditLogs` tablosu: giriş başarılı/başarısız, çıkış, kullanıcı oluşturma/kayıt, rol ve durum değişikliği, parola değişimi/sıfırlama, efekt/preset/paket oluşturma-güncelleme-silme, yerleşik efektlerin eşitlenmesi. Parola ve belirteç yazılmaz; yalnız Admin okuyabilir; yazma hatası ana işlemi bozmaz.
6. **Efektler neden shader?** Efekt "her piksel için bir fonksiyon"dur (renk = f(konum, zaman, ayarlar)); shader dili tam olarak bunu yazdırır, ShaderToy gibi kaynaklardan da çevrilebilir. Efekti tek metin dosyası yapınca kullanıcı ve yapay zekâ yeni efekt yazabiliyor; kaydırıcılar dosyadaki işaretlerden kendiliğinden çıkıyor. (Kontrol: `MyProject.Effects\EffectChain.cs` — burada Skia efekti bellekteki bir bitmap üzerinde, yani işlemcide çalıştırıyor; "GPU'da çalışır" deme.)
7. **Aynı girdi hep aynı çıktıyı veriyor mu (belirlenimlilik)?** Evet. Rastgelelik yalnız `hash12(konum + uSeed)` gibi tohumdan gelir; tohum projeye yazılır, zaman kare numarasından hesaplanır. Render yolunda `System.Random` yok; bunu `RenderSandbox`/`EngineSandbox` sınar.
8. **ffmpeg neden ayrı süreç?** Lisans (LGPL/GPL) nedeniyle onu kendi koduna bağlamak yerine ayrı program olarak çalıştırıyoruz; her codec'i hazır alıyoruz, ffmpeg çökerse uygulama çökmüyor. Süreçler Job Object'e bağlı: uygulama kapanınca onlar da kapanır.
9. **Büyük videoda bellek nasıl yönetiliyor?** Video baştan okunmaz; kare kare akar. 1080p bir kare ≈ 8,3 MB olduğundan tamponlar döngüden önce bir kez ayrılıp yeniden kullanılır (kare başına `new byte[]` büyük nesne yığınını parçalardı). Önizleme ayrı bir iş parçacığında çizilir, arayüze bitmiş kare verilir.
10. **Testler nasıl yapılıyor?** Her katmanın argümansız çalışan konsol programı (sandbox) var; her kontrol `GEÇTİ`/`KALDI` yazar. `check.ps1` derler ve 12 sandbox'ın hepsini çalıştırır; çıkış kodu 0 = hepsi geçti. Görüntü testleri kodlanmış mp4'te değil, ham kare/PNG üzerinde yapılır.
11. **Geri al/yinele nasıl çalışıyor?** Her düzenleme bir komuttur (`addEffect`, `setParam`, `placePack`…). Her komuttan önce proje belgesinin JSON görüntüsü geri alma yığınına yazılır; Geri Al bu görüntüyü geri yükler (ayrı "ters komut" kodu yok, bu yüzden hata yapma riski düşük). Yığın en çok 200 adım; aynı ayarı 1 sn içinde art arda değiştirmek (kaydırıcı sürüklemek) tek adım sayılır. Form yalnız komut gönderir; aynı komutlar `vfxcli`'de de çalışır (`MyProject.Engine\EditorSession.cs`).
12. **Telefon videosu neden bazen ters/yan çıkar, nasıl çözüldü?** ffprobe kodlanmış boyutu verir (1280x720) ama ffmpeg kareyi döndürüp verir (720x1280); kare boyutu hep döndürülmüş boyuttan alınır, içe aktarma sırasında da rotasyon ve HDR normalize edilir.

## Yedek plan (ffmpeg / veritabanı sorun çıkarırsa)

Sunumdan **önce** (evde, sorunsuzken) yedek çıktıyı üret:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\demo\demo_hazirla.ps1 -Video C:\klipler\yatay.mp4
powershell -NoProfile -ExecutionPolicy Bypass -File tools\demo\ekran_goruntuleri.ps1
```

- Çıktılar `Videolar\VfxDemo` klasöründe: `demo_cikti.mp4` (efektli video), `kare_1_darbe.png`, `kare_2_rgb.png`, `kare_3_glitch.png`, `describe.txt`. Bunları USB'ye de kopyala.
- **ffmpeg çalışmazsa** (video açılmıyor): hazır `demo_cikti.mp4`'ü oynat; "aynı işi uygulama içinde yapıyorum" diyerek `docs\img\` altındaki ekran görüntülerini göster.
- **Veritabanı bağlanmazsa** (giriş/preset/paket çalışmaz): ekran görüntülerini ve `vfxcli` bonusunu göster (`vfxcli` veritabanı kullanmaz); kodu açıp katmanlı yapıyı ve sandbox çıktılarını (`check.ps1`) anlat.
- Her iki durumda da **panik yok**: sorunu bir cümleyle söyle ("ffmpeg PATH'te değil, yedek çıktıyı gösteriyorum") ve akışa devam et.
