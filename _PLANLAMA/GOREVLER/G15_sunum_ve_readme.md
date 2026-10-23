# G15 · Teslim README'si + sunum senaryosu + demo betiği

| Alan | Değer |
|---|---|
| Dalga | 8 |
| Bağımlılık | G22, G23, G24 ✅ (commit 12a7f18) |
| Boyut | orta (effort high: belge kalitesi + uçtan uca demo betiği) |
| Durum | 📝 prompt hazır |

> M1 gösterimi (~4 Kasım) için. G25 (kod: tasarım cilası) ile AYNI ANDA çalışır; G15 kod dosyasına dokunmaz.
> Mimari/efekt matematiği özetini öğrenciye BM ayrıca anlatacak (sağlamlaştırma günü); bu görev onun yerine geçmez.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi, sonra docs\EFEKT_YAZMA.md, docs\VFXCLI.md, docs\TASARIM.md'yi oku. Kurulum bilgisi için: Database\CreateDatabase.sql,
  Database\CreateEffectTables.sql, MyProject.UI\App.config (bağlantı dizesi), MyProject.UI\Program.cs (açılışta ne olur), .gitignore, check.ps1,
  MyProject.Video\FfmpegLocator (ya da ffmpeg yolunu bulan sınıf; grep "ffmpeg" ile bul). Bu promptla çelişirse bu prompt geçerlidir.
- Bu görev KOD DEĞİŞTİRMEZ. Yazacağın dosyalar YALNIZ: C:\Proje\README.md (yeni), docs\SUNUM.md (yeni), docs\img\ (yeni, ekran görüntüleri),
  docs\EFEKT_YAZMA.md (yalnız §3 kategori satırı), tools\demo\ (yeni: PowerShell betikleri + kısa README.md).
- AYNI ANDA başka bir worker (G25 · tasarım cilası) KOD dosyalarını değiştiriyor (UI, Controls, Effects\EffectCategories). Kod dosyalarına DOKUNMA.
  Ekran görüntülerin G25'ten önceki görünümü yakalayabilir — bu yüzden kopyalama işini yeniden çalıştırılabilir bir betikle yap (aşağıda).
- check.ps1'i G25 de çalıştırabilir; sen check.ps1'i yalnız bir kez, en sonda çalıştır (KALDI görürsen ilgili sandbox'ı tek başına yeniden çalıştır, raporda yaz).
  MyProject.UI.exe açıksa KAPATMA.
- Teslimde `_PLANLAMA\` klasörü SİLİNECEK: README ve SUNUM ona BAĞLANTI VERMEZ, ondan söz etmez. Parolalar (KULLANICILAR_VE_SIFRELER.txt, git'te yok) README'ye YAZILMAZ.

## 1) README.md (Türkçe, ≤ 220 satır; hocaya ve kurulumu yapacak kişiye)
  - Başlık + tek paragraf: "Matematikle üretilen efektleri (SkSL shader) videolara uygulayan, efektleri zamanlamasıyla preset ve paket olarak kaydeden,
    giriş-kayıt sistemli WinForms video efekt editörü."
  - Ekran görüntüleri (docs\img\, koyu tema): editör, Parametreler + zarf, Presetlerim kartları, shader editörü, dışa aktarma; bir tane de açık tema editör.
  - Özellikler (madde, sayılarla): 16 yerleşik efekt (kategori kategori adları), canlı önizleme 480p, CapCut düzeni + katmanlı sürükle-bırak zaman çizgisi,
    preset/paket CRUD, kendi efektini yaz (satır numaralı hata, 1080p ağırlık tahmini), koyu/açık tema, dışa aktarma (ses, iptal), giriş/kayıt/rol/denetim kaydı,
    vfxcli (komut satırı; LLM'ler için).
  - Gereksinimler: Windows 10/11 x64, .NET Framework 4.8, SQL Server (Express olur), ffmpeg "full" derleme (gyan.dev; HDR telefon videoları için zscale filtresi
    gerekir — yoksa uygulama açılışta uyarır), Visual C++ 2015–2022 x64 yeniden dağıtılabilir paketi (SkiaSharp'ın yerel kütüphanesi için; yoksa
    "Unable to load DLL 'libSkiaSharp'" hatası). Derlemek için Visual Studio 2022 ya da .NET SDK.
  - Kurulum adımları (numaralı, kopyala-yapıştır komutlarla): SQL script sırası (sqlcmd satırları), sunucu adı farklıysa (localhost / .\SQLEXPRESS) App.config'te
    nereyi değiştireceği, ffmpeg'i PATH'e ekleme ve `ffmpeg -filters | findstr zscale` kontrolü, derleme (`dotnet build MyProject.sln`), çalıştırma (exe yolu).
    İlk açılışta yerleşik efektlerin veritabanına eşitlendiğini söyle. İlk hesap: kayıt ekranından oluşturulur (ve CreateDatabase.sql'de yönetici tohumu varsa
    yalnız VARLIĞINI söyle, parolasını yazma).
  - Kullanım (kısa akış, 8–10 adım) → ayrıntı docs\SUNUM.md.
  - Mimari (kısa): katmanlar (Entities ← Helpers ← DAL ← BLL ← UI; UI → Engine → Effects, Video), bir ASCII şema; "efekt = tek .sksl dosyası" (docs\EFEKT_YAZMA.md);
    belirlenimlilik; komut katmanı + geri al.
  - Kalite: check.ps1 (12 sandbox; ne sınar — 1 satır her biri), `VFX_PERF_STRICT=1`.
  - Sorun giderme tablosu: libSkiaSharp yüklenemedi → VC++ paketi + x64; "ffmpeg bulunamadı" → PATH; HDR video soluk/uyarı → full ffmpeg; SQL bağlanamadı →
    sunucu adı/App.config; derleme "dosya kullanımda" → açık MyProject.UI.exe'yi kapat; Türkçe ondalık virgül → uygulama InvariantCulture kullanır (bilgi).
  - Lisanslar: SkiaSharp (MIT), Newtonsoft.Json (MIT), ffmpeg (LGPL/GPL derlemeye göre; uygulama ffmpeg'i ayrı süreç olarak çalıştırır, dağıtmaz).
## 2) docs\SUNUM.md — hocaya 10 dakikalık gösterim senaryosu
  - Hazırlık listesi (sunumdan önce): DB hazır, ffmpeg kontrolü, 2 kısa test klibi (biri yatay, biri telefon dikey; 5–15 sn), tema seçimi, demo betiğiyle
    üretilmiş yedek çıktı videosu (aşağıda), ekran çözünürlüğü ≥ 1280x800.
  - Dakika dakika akış (her adımda: ne tıklanır, ekranda ne görülür, ne söylenir — 1–2 cümle): kayıt/giriş → Video Aç (çalışma kopyası: VFR/rotasyon/HDR
    normalize) → kütüphaneden efekti zaman çizgisine sürükle → Parametreler + zarf grafiği ("uEnv: efektin ne zaman ne kadar güçlü olduğu") → preset olarak kaydet
    → Presetlerim kartları (üstüne gelince oynar) → paket oluştur (shake + flash + shake) → paketi zaman çizgisine bırak (tek Geri Al) → dışa aktar → shader editöründe
    kendi efektini yaz (bir satırı boz → satır numaralı hata; düzelt → ağırlık tahmini) → tema değiştir → (bonus) vfxcli ile aynı işi komut satırından.
  - "Hocanın sorabileceği sorular" (8–12 soru, 2–3 cümlelik yanıt): katmanlı mimari ve neden; SQL enjeksiyonu nasıl önlendi (SqlParameter); kayıt sahipliği
    (UserId kontrolü serviste + SQL'de); parolalar (PBKDF2 — hocanın PasswordHasher'ı); denetim kaydı; efektler neden shader (GPU dili, her piksel için bir
    fonksiyon); belirlenimlilik (tohum); neden ffmpeg ayrı süreç; büyük videoda bellek (kare kare akış, tampon yeniden kullanımı); test nasıl yapılıyor (sandbox'lar).
    Kod dosyalarını okuyup yanıtları DOĞRU yaz; emin olmadığın şeyi uydurma, "kontrol: <dosya>" diye not düş.
  - Yedek plan: ffmpeg/DB sorun çıkarırsa → demo betiğinin önceden ürettiği çıktı videosu + ekran görüntüleri.
## 3) tools\demo\ — yeniden çalıştırılabilir betikler (PowerShell 5.1 uyumlu; Türkçe metni dosyadan yaz, kodlama UTF-8 BOM'lu .ps1 olsun ki PS 5.1 doğru okusun)
  - demo_hazirla.ps1 -Video <yol> [-Cikti <klasör>]: vfxcli ile (exe: tools\vfxcli\bin\Debug\net48\vfxcli.exe; yoksa önce `dotnet build`) yeni proje → bir komut
    dizisi (ör. 1.0 sn shake + flash + zoompunch, 3.0 sn rgbsplit + shake, 5.0 sn blockglitch, tüm klipte hafif vignette — klibin süresine göre ölçekle ki her
    an süreden küçük olsun) → describe çıktısı → 3 kare PNG (vuruş anları) → render mp4. Her adımda çıkış kodunu kontrol et; hata olursa vfxcli'nin JSON hatasını
    göster ve dur. Sonunda çıktı yolları.
  - ekran_goruntuleri.ps1: sandbox'ların ürettiği PNG'leri (%TEMP%\EditorUiSandbox\editor_layout_dark.png vb. — hangi dosyaların var olduğuna bakıp seç)
    docs\img\'e anlamlı adlarla kopyalar; eksikse hangi sandbox'ın çalıştırılacağını söyler. README bu adları kullanır.
  - tools\demo\README.md: iki betiğin kullanımı (5–10 satır).
  - Dene: ffmpeg ile 12 sn'lik sentetik klip üret (testsrc2 + sine ses, 1280x720 30 fps) ve demo_hazirla.ps1'i ona çalıştır → çıkış 0, mp4 ve 3 PNG oluştu.
    (Gerçek telefon klibi yok; olursa öğrenci kendisi çalıştıracak.)
## 4) docs\EFEKT_YAZMA.md §3 — kategori satırı
  `category` açıklamasını şu sıralı listeyle değiştir: `Darbe`, `Renk`, `Bozulma`, `Doku`, `Çerçeve`, `Işık`, `Genel` (bilinmeyen kategori "Genel" altında
  gösterilir). Belgenin başka yerine dokunma. (G25 aynı listeyi koda — Effects\EffectCategories — koyuyor.)

## Hedef değerler
README ≤ 220 satır, SUNUM ≤ 180 satır; her komut kopyala-yapıştır çalışır; bağlantılar göreli ve var olan dosyalara; ekran görüntüleri ≤ 400 KB/adet.

## DOKUNMA
- Tüm kod dosyaları (.cs, .csproj, .sln, .sksl, sandbox'lar), check.ps1, CLAUDE.md, docs\TASARIM.md, docs\VFXCLI.md (yalnız OKU). _PLANLAMA\ içinde yalnız bu
  dosyanın "WORKER RAPORU". git commit ATMA.

## Bitti sayılır
- [ ] README.md, docs\SUNUM.md, tools\demo\ (2 betik + README), docs\img\ (≥ 6 PNG), EFEKT_YAZMA §3 güncel
- [ ] demo_hazirla.ps1 sentetik klipte çıkış 0; çıktı mp4 + 3 PNG yolları raporda; describe çıktısı raporda (ilk 15 satır)
- [ ] README'deki her göreli bağlantı var olan dosyayı gösteriyor (betikle ya da elle kontrol; raporda)
- [ ] check.ps1 → çıkış 0 (G25'in yarım hâli yüzünden kalırsa açıklama)
- [ ] README ve SUNUM'da "_PLANLAMA" ve parola YOK (grep)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: yazılan dosyalar, Bitti sayılır ✅/❌, demo betiği çıktısı, `git status --short`, "Hocanın sorabileceği
sorular"da emin olamadığın yanıtlar (dosya adıyla), ve öğrenciye "Ne öğrendik?" (3–5 cümle: iyi bir kurulum belgesinin neden komutlarla ve sorun giderme
tablosuyla yazıldığı; yedek planlı sunumun değeri).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- README'yi temiz makine gözüyle oku: adımlar sırayla uygulanınca çalışır mı (sağlamlaştırma gününde öğrenciyle gerçekten dene).
- "Hocanın soruları" yanıtlarını kodla karşılaştır (PBKDF2 yineleme sayısı, audit olayları).
- G25 bitince ekran_goruntuleri.ps1'i yeniden çalıştır (yeni görünüm).

---

## WORKER RAPORU

**Yazılan dosyalar:** `README.md` (151 satır), `docs\SUNUM.md` (75 satır, uzun satırlı tablolar), `docs\img\` (12 PNG, hepsi ≤ 194 KB), `tools\demo\demo_hazirla.ps1`, `tools\demo\ekran_goruntuleri.ps1` (ikisi UTF-8 BOM'lu), `tools\demo\README.md`, `docs\EFEKT_YAZMA.md` §3 kategori satırı (yalnız o satır). Kod dosyasına dokunulmadı.

**Bitti sayılır**
- ✅ README, SUNUM, tools\demo (2 betik + README), docs\img (12 PNG ≥ 6), EFEKT_YAZMA §3 güncel
- ✅ demo_hazirla.ps1 sentetik klipte çıkış 0 (12 sn 1280x720 testsrc2+sine, `-Yukseklik 360`; ayrıca 4 sn 720x1280 dikey klip tam boyutta da çıkış 0; olmayan video → çıkış 1 + mesaj; bozuk dosya → vfxcli hatası gösterilip çıkış 1). Çıktı klasörü: `%TEMP%\...\scratchpad\demo\` içinde `demo_cikti.mp4` (1,2 MB), `kare_1_darbe.png`, `kare_2_rgb.png`, `kare_3_glitch.png`, `describe.txt`, `demo.vfxproj`, `komutlar.json`. Varsayılan çıktı klasörü `Videolar\VfxDemo`.
- ✅ Göreli bağlantılar elle/betikle denendi (README: 4 belge + 6 görüntü, SUNUM: 2 belge) — hepsi var.
- ✅ check.ps1 → çıkış 0, "TÜM KONTROLLER GEÇTİ (12 sandbox)" (G25 çalışırken; yine de geçti).
- ✅ README ve SUNUM'da `_PLANLAMA` ve parola yok (grep boş). Yönetici yükseltme SQL'inde yalnız örnek e-posta var.

**describe çıktısı (ilk satırlar, 12 sn'lik sentetik klip):**
```
Proje · v1 · 30/1 fps · medya: 63806e6a78cab85e.mp4 (12.005 sn, 1280x720)
Efekt zinciri (7):
  1. fx_1 shake       1.000–1.340 sn  amplitude=12 frequency=14  int=1 mix=1 seed=9462524
  2. fx_2 flash       1.000–1.283 sn  strength=0.85 color=#FFF2C0  int=1 mix=1 seed=16355066
  3. fx_3 zoompunch   1.000–1.280 sn  scale=0.15 cx=0.5 cy=0.5  int=1 mix=1 seed=3603240
  4. fx_4 rgbsplit    3.000–3.450 sn  shift=10 angle=0  int=1 mix=1 seed=67462
  5. fx_5 shake       3.000–3.340 sn  amplitude=12 frequency=14  int=1 mix=1 seed=1700760
  6. fx_6 blockglitch 5.000–5.383 sn  stripHeight=40 maxShift=60 speed=12 probability=0.35 channelSplit=8  int=1 mix=1 seed=1257829
  7. fx_7 vignette    0.000–12.005 sn  strength=0.8 radius=0.75 softness=0.45  int=0.5 mix=1 seed=15403331
İşaretler (0): —
```

**git status --short (check.ps1 sonrası; G25'in değişiklikleri karışık, benimkiler):** `?? README.md`, `?? docs/SUNUM.md`, `?? docs/img/`, `?? tools/demo/`, ` M docs/EFEKT_YAZMA.md`. Diğer ` M`/`D`/`??` satırları (MyProject.UI\*, tools\Shared, EffectCategories.cs, sandbox csproj'ları) G25'indir.

**Dikkat / sonradan yapılacaklar**
- `docs\img` ekran görüntüleri G25'ten ÖNCEKİ görünümdür (o sırada sandbox çıktıları). G25 bitince: ilgili sandbox'ları çalıştır (check.ps1 yeterli) → `tools\demo\ekran_goruntuleri.ps1`. Presetlerim görüntüsünde sandbox test verisi adları var ("UI Bozuk Efektli" vb.); gerçek hesapla çekilmiş bir görüntü daha iyi olur.
- `docs\EFEKT_YAZMA.md` §11 tablosunda `rgbsplit` adı "RGB Ayrışması" yazıyor, yerleşik dosyada "RGB Kayma" (§3'ten başka yere dokunmadım).
- Veritabanı betiklerinde yönetici tohumu YOK; README yöneticiyi kayıtlı hesabı `UPDATE Users SET RoleId = Admin` ile yükselterek yapmayı söylüyor. Hocanın ortamında hazır admin varsa bu adım gereksiz.
- README "HDR video açılırken uyarır" diyor (kod: `MediaImporter` içe aktarmada hata verir); görev metnindeki "açılışta uyarır" doğru değildi.
- `demo_hazirla.ps1` stdout'u UTF-8 okur; PowerShell 5.1'de denendi.

**Hocanın sorabileceği sorular — emin olamadıklarım**
- Soru 6 (neden shader / GPU?): `MyProject.Effects\EffectChain.cs` efekti `SKCanvas(SKBitmap)` üzerinde çiziyor, GRContext yok → işlemcide çalışıyor; yanıta "GPU'da çalışır deme" notu koydum. Kesin teyit: EffectChain.cs.
- Soru 2 (LIKE kaçışı): `MyProject.DAL\SqlLike.cs` yalnız adından/başlığından anladım, içini okumadım → "kontrol" notu var.
- Soru 11 (geri al yığını): `EditorSession.cs` ayrıntısı okunmadı, yalnız `_undo/_redo` ve komut kaydı görüldü → "kontrol" notu var.
- Soru 4 (PBKDF2 100.000 yineleme, 16 bayt salt, sabit zamanlı karşılaştırma, belirteç özeti/süre/tek kullanım) ve Soru 5 (olay listesi) kodla doğrulandı.

**Ne öğrendik?** İyi bir kurulum belgesi, temiz bir makinede sırayla uygulanınca çalışmalıdır; bu yüzden her adım kopyala-yapıştır komutla yazılır ve "çalıştı mı" kontrolü verilir (ör. `ffmpeg -filters | findstr zscale`). Sorun giderme tablosu, kurulumda en sık takılan belirtiyi (libSkiaSharp, ffmpeg, SQL adı) çözüme bağlar; böylece sunumda panik yerine tek satırlık çözüm bulunur. Yedek planlı sunum de aynı fikirdir: demo sırasında ffmpeg ya da veritabanı çökerse önceden üretilmiş video ve ekran görüntüleri gösteriyi kurtarır; yedeği betikle tekrar üretilebilir yapmak, arayüz değiştiğinde onu bayatlamaktan korur.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-23 · ✅ ONAY (BM küçük belge düzeltmeleriyle)**
- README 151 satır: kopyala-yapıştır kurulum (sqlcmd sırası, App.config, winget Gyan.FFmpeg + zscale kontrolü), sorun giderme tablosu, mimari, 12 sandbox
  tablosu; parola ve _PLANLAMA yok. Yönetici tohumu olmadığı doğru tespit (UPDATE ile yükseltme).
- demo_hazirla.ps1 sentetik klipte çıkış 0 (describe çıktısı 7 efekt, doğru). docs\img 12 PNG (G25 ÖNCESİ görünüm → G25 sonrası ekran_goruntuleri.ps1 yeniden).
- BM doğruladı/düzeltti: SUNUM S2 (SqlLike: `[`, `%`, `_` köşeli paranteze — doğru, "kontrol" notu kaldırıldı), S11 (geri al = komuttan önce belge JSON
  görüntüsü, 200 adım, ≤ 1 sn birleştirme — yanıt eksikti, düzeltildi), S6 (CPU'da çalışır notu doğru), EFEKT_YAZMA §11 rgbsplit adı "RGB Kayma".
- Sağlamlaştırma gününde: README'yi baştan sona öğrenciyle uygula; Presetlerim görüntüsünü test verisi yerine gerçek hesapla yeniden çek.
