# YOL HARİTASI

> Gün/hafta yok; **dalga** var. Bir dalgadaki görevler birbirinden bağımsızdır, aynı anda farklı Sonnet sohbetlerinde
> yürütülebilir. Bir dalga, öncekinin görevleri ✅ olunca açılır. Görev promptları `GOREVLER/` altında.
> Durumlar: ⬜ yazılmadı · 📝 prompt hazır · 🔨 worker'da · 🔎 incelemede · ✅ onaylandı · 🔁 düzeltme
> Son güncelleme: 2026-11-29 (Oturum 20). Aşağıdaki "GÜNCEL" bölümü geçerlidir; M1/M2/M3 tabloları tarihçedir.

## GÜNCEL YOL HARİTASI (2026-12-08) — mobil + bilgisayar (ticari yön; öneri, öğrenci onayı bekliyor)

**Hedef:** (1) okul teslimi = bugünkü Windows editörü; (2) para kazanan **Android video editörü**: telefona uygun normal (elle) editör, edit kitlesine özgü efekt ve araçlarla; reklam, İngilizce. **Otomatik mod sonradan eklenir** (öğrenci 2026-12-08: yapması zor, güzel olması daha zor); (3) teslimden sonra Windows sürümü =
**"Atölye"**: efekt ve stil üretilip telefona paylaşılır; ileride ücretli masaüstü araç (sessizlik ve "ıı" kesici).
Belgeler: `TICARI\00_OZET_ONERI.md` (araştırma + vizyon), `TICARI\DIS_LLM_GERIBILDIRIM_DEGERLENDIRME.md`, `TICARI\galeri\` (efekt ayıklama).

**Ana kural:** Yeni "edit" özellikleri ÖNCE C# motorunda + vfxcli'de yapılır. Burada hızlı denenir, belirlenimli testi olur, yapay zekâ ile kullanılabilir.
Telefon sürümü bunları ya aynen alır (C# seçilirse) ya da **referans uygulama + altın test verisi** olarak kullanır (React Native/TypeScript seçilirse).
Bu yüzden teknoloji deneyi (M0) erkene alındı: hangi kodun telefona aynen geçeceğini o söyler.

| Sıra | İz | Dalga | İçerik |
|---|---|---|---|
| 1 | Ortak | **T1 bitir** | G74 medya soyutlaması + G75 saf C# sessizlik/LUFS (yarıda) → BM inceleme + strict + commit |
| 2 | Mobil | **M0 · Karar** | (0) **telefon ekran taslakları** (zaman çizgisi dikey ekranda nasıl olur: CapCut/Alight Motion/VN incelemesi + bizim kağıt taslağımız). (a) Öğrenci galeride efektleri işaretler (Evet / Geliştir / Hayır) → mobil efekt listesi. (b) **Android deneyi:** React Native + Skia ile Kotlin + AGSL karşılaştırılır; ölçü: gaussblur + LinearBlend + 1080p dışa aktarma, ms/kare. Öğrencinin telefonu gerekir. (c) Talep testi: vfxcli ile 5–10 vuruşa senkron edit demosu → TikTok/Shorts. Sonuç: yığın + niş kesinleşir |
| 3 | PC | **D9-2 parti 2 (ince)** | Dış LLM hatası: efekt sınırı ana medya değil proje süresi (EffectCommands.cs:749). C26 tutamak, G68-b, check-effect geçiş hatası, kırılgan testler. Eşleme tablosundan yalnız kullanımı engelleyenler |
| 4 | Ortak | **T2 · Elle edit yardımcıları** | Elle edit yapanı hızlandıran yarı otomatik araçlar (otomatik mod değil): vuruş işaretleri + vuruşa yapışma (var, telefona taşınacak), müziğin yapısı (giriş, drop, bölümler) işaret olarak, "seçili kesmeleri vuruşa hizala", hazır **kombolar** (efekt + geçiş + hız rampası + ses tek dokunuşta: velocity / anime / futbol), **kodla SFX v1** (whoosh, darbe, riser, bas düşüşü, glitch) + kitaplık |
| 4b | Ortak | **K1 · Çekirdek efekt kalitesi** (öğrenci 2026-12-08) | Edit kitlesinin en çok kullandığı 10–15 efekt "mükemmel" olacak (ör. shake, zoom punch, flash, RGB split, yön/zoom bulanıklığı geçişleri, whip, glow, darbe karesi, hız rampası). Önce araştırma: `TICARI\F_edit_cekirdek_efektler.md` (kullanım sıralaması, iyi sürümün sayısal tanımı, bizimkilerin eksikleri). Sonra her biri için A/B: referans ölçümü + bizim render, kabul ölçütü sayıyla, öğrenci gözüyle onay. Galeride "Geliştir" işaretlenenler de bu dalgaya |
| 5 | Ortak | **T3 · İngilizce** | C68: dize tablosu + hata kodlarıyla yerelleştirme; arayüz ve çekirdek mesajları; efekt üst bilgileri `name_en`/`desc_en` |
| 6 | Ortak | **T4 · Edit görünümü** | Parçacık üreticisi (derinlikli bokeh küreleri), `lightsweep` geçişi, `streak` (anamorfik çizgi, "yalnız küçük kaynaklar"), `rimlight`, glow için boyut süzgeci, harf harf yazı animasyonu (bulanıktan nete, harf aralığı açılması), serif ve sinematik fontlar (OFL), LUT + eğriler |
| 7 | Ortak | **T5 · Kodla müzik v1** | G73 sentetik müziğinden ürün kalitesine: phonk/drift + trap/EDM; CC0 ses örnekleri + kodla dizme; vuruş ve drop kesin bilinir → kusursuz senkron. Öğrenci dinleyip onaylar |
| 8 | PC | **Okul kapanışı** | D10 tasarım (ince), ortak kullanım oturumu, sağlamlaştırma, **Teslim** (hoca deyince) → `okul-teslim` etiketi → ticari depo açılır (klon, giriş/SQL çıkar) |
| 9 | Mobil | **M1 · Android ilk sürüm (elle editör)** | Dikey ekrana uygun zaman çizgisi (dokunmatik: sürükle, kırp, böl, yakınlaştır), çok katman, mobil listedeki efektler + geçişler (galeriden), keyframe, yazı, müzik + vuruş işaretleri + yapışma, kombolar, SFX, hız rampası/dondurma, önizleme, 1080p dışa aktarma; filigran + ödüllü reklam, tek seferlik "reklamsız" satın alma; gizlilik/UMP/Data Safety; Play kapalı test (12 kişi × 14 gün) → yayın |
| 10 | Mobil | **M2** | **Proje/kombo linki paylaşımı** (viral döngü), maske, 2.5B kamera (iz Z + kamera z/fov) + parallax, karakteri ayırma (lisansı temiz model), çevrimdışı hareketli altyazı, kodla müzik kitaplığı, iOS |
| 10b | Mobil | **M3 · Otomatik mod** | Klipler + müzik → hazır edit (`cutToBeats` + stil kuralları + en iyi an seçimi). Önce PC motorunda denenir, güzel olursa telefona girer; olmazsa yarı otomatik araçlarla kalınır |
| 10c | Ortak | **Şablonlar + trend paketleri** (öğrenci 2026-12-09) | CapCut tarzı **yer tutuculu şablon**: sabit zamanlama + efekt + yazı, kullanıcı yalnız klip slotlarını doldurur (otomatik moddan çok daha kolay). Trend paketleri (ör. "7 günah", karakter tanıtım kartı, sıralama/tier, manga panel, geri sayım) sunucudan indirilir, güncelleme gerekmez; vfxcli + LLM ile saatler içinde üretilir. Varlıklar: önce kodla (shader/SDF/üretici: halka, yedigen, mühür, çizgi çizim, ışık); 3B gereken (dönen kafatası, 3B yazı) Blender/Three.js ile dışarıda render → alfalı video (C67). Kural: başkasının çizimi/logosu/müziği kopyalanmaz, KAVRAM serbesttir |
| 11 | PC | **Atölye + masaüstü ürün** | Windows'ta efekt/stil yaratma (ileride düğüm editörü) → telefona paylaşma; ücretli masaüstü araç: sessizlik + "ıı" kesici (önce İngilizce; Türkçe için kendi küçük modelimiz) |

**Eski plandan değişenler:**
- D11 ve D12 tek tek değil, edit kitlesine yarayan parçalarıyla T4'e girdi. Şekil katmanı, kalan ~40 doku üreticisi ve dikey bulanık dolgu sonraya kaldı.
- Şeffaf video içe aktarma T4'ün yanında küçük iş olarak kalır.
- Rafta olanlar aynen rafta.

---

## ESKİ YOL HARİTASI (2026-11-29; 2026-12-08'de yukarıdakiyle değişti)

**Zaman:** Teslim Aralık'tı; hoca biraz daha uzattı (yeni tarih öğrencide). Acele yok. Yeni özelliklerin yanında düzeltme ve tasarım dalgaları da var.
**Bitti (D1–D9, son commit 061c11c; D9 strict tam koşusu öğrenci deyince):** vfxcli/MCP, çok geçişli efektler, analiz, Geçmiş/komut kutusu/Önce-Sonra, modülatör, niyet komutları,
93 efekt (29'u shaders.com MIT), 25 geçiş, Kütüphanem, renk anahtarı (klip sonuna kadar), üretici katman (8 üretici, videosuz proje + dışa aktarma),
D8 AMV (hız rampası, dondurma, ters, darbe karesi), D9 motor↔arayüz eşliği (Güç intensityMax, parametre ◆, efekt maskesi, ses klibi, yazı gelişmiş, Ken Burns, hitFrame).
**2026-11-29 kararı (öğrenci):** tasarım (D10) D12'den sonraya; sentetik müzik üretici D9-2'ye (erkene).

| Sıra | Dalga | İçerik | Kaynak |
|---|---|---|---|
| ✅ | **D8 · AMV** | Hız rampası arayüzü + hazır rampalar, kare dondurma, ters oynatma ‖ darbe karesi kombosu (dondurma + posterize/halftone + YENİ radyal patlama) + çizgi roman yazı stili ("POW") + vuruşa geçiş | C45-2, C55, G46 |
| ✅ | **D9 · Düzeltme** | **İLK İŞ (BM, kod yok): motor↔arayüz eşleme tablosu** → `_PLANLAMA\MOTOR_ARAYUZ_ESLEME.md`: her komut × öğe türü (klip/efekt/yazı/üretici/kamera) × argüman için arayüz yolu ya da "YOK"; komut düzeyi tarama: 53 komutun 50'si arayüzde, hiç çağrılmayan `clearKeyframes`, `clearModulators`, `setWord`. "YOK"lar D9 görevlerine ve ortak kullanım oturumunun kontrol listesine girer. **Öğrenci bulguları (BM doğruladı):** Güç kaydırıcısı 50 efektte 1'den sonra etkisiz (efekt başına üst sınır); efekt parametresine keyframe arayüzü (satır başına ◆, işaret, test); efekt maskesi arayüzü (motor var, denetçide yok); yön/merkez için ekranda tutamak (C26). D7 backlog: colorkey ≤ 40 ms (Y/CbCr ön-hesap), denetçide untilEnd "Tutma" kutusu, efekt izinde "sona kadar" çoğaltma, üreticide bölme sonrası zaman sürekliliği, LeaveComposition oynatma kafası, `wave` türü/açı, EFEKT_YAZMA §13.1 notu; kırılgan testler (PresetUi 13e, G49-5, Library sekme ~100 ms, tek seferlik 0xC0000374) + D8'den çıkanlar | G52/G59 raporları |
| 1 | **D9-2 · Kalan düzeltmeler + müzik üretici** | (a) C26 yön/merkez tutamağı, G68-b ters klip eşlemesi (SignalProvider, ProjectAnalysis, IntentPlanners), PropertyEdit.AddPlain shake.*, G64 rozet hız kontrolü strict kapısı, D7 backlog (colorkey, sona kadar çoğaltma, üretici bölme sürekliliği, `wave`), eşleme tablosunda kalan "YOK"lar, kırılgan testler; kullanımı engelleyen tasarım sorunu çıkarsa (ör. yazı denetçisi) burada. (b) **Sentetik müzik üretici** (tohumlu, belirlenimli, lisanssız): davul + bas + akor + gürültü katmanları, 6–8 senaryo (net 4/4, sessiz giriş + drop, tempo değişimi, swing, davulu bastıran bas, davulsuz piyano, gürültü, sözlü pop benzeri orta bant) + her birinin doğru vuruş listesi → vuruş bulma bu listelere karşı puanlanır (ör. bulunan/kaçan/uydurma, ±20 ms); bulunan zayıflıklar aynı görevde düzeltilir. Bugünkü `ClickTrack` (VideoSandbox G45) bunun yerine geçer/genişler | D9 eşleme, G45, öğrenci |
| 2 | **D11 · Motion grafik** | Şekil katmanı (dikdörtgen/daire/yol + "çizgiyi çiz"), yazıda harf/kelime kaydırmalı animasyon, kalan ~40 shaders.com doku üreticisi (G52-b), anime aura akışı (A yolu), **şeffaf video / PNG dizisi içe aktarma** (alfalı webm/mov/ProRes 4444 + `kare_%04d.png`; dış araçlarda üretilen animasyon — Three.js, Blender, AE — editöre katman olur; şu an MediaImporter yuv420p'ye çevirip alfayı atıyor, MediaImporter.cs:230; önce gerçek alfalı dosyayla doğrula) | C49, C54, C17, C67 |
| 3 | **D12 · Görünüm** | Harekete bağlı bulanıklık ("deklanşör"), LUT (.cube), dikey videoda bulanık dolgu arka plan, filmgrain tane boyutu, yeni yazı tipleri (OFL), yuvarlak/çokgen maske | C45-5, C40, C19, C66 |
| 4 | **D10 · Tasarım** (D12'den sonra) | Önce BM tüm ekranların koyu/açık PNG turu + öğrencinin istek listesi → tutarlılık (boşluk, ikon, yazı), 1280'de araç şeridi (✦ yalnız simge), denetçi kalabalığı (yazı denetçisi sıkışık), klip efektlerinin zaman çizgisinde görünmesi, boş durumlar/ilk açılış, simgeler; ekran başına küçük görevler | TASARIM.md, öğrenci |
| 5 | **Sağlamlaştırma** | Gerçek müzikle vuruş bulma (öğrenciden 1 lisansı temiz parça: phonk/EDM, sessiz giriş + drop — Pixabay ya da YouTube Ses Kitaplığı; `testdata\muzik\`, git dışı; demoda da bu), gerçek telefon klipleri, temiz makinede kurulum + ilk açılış sağlık kontrolü (C43), uzun projede hız | C43, C52 |
| 6 | **Teslim** (hoca deyince) | Demo provası (tools\demo), G56 teslim paketi, G55-b (HTTPS sıfırlama, ilk giriş e-posta kodu, parola 8/6 kararı öğrencinin), F04–F10, hocaya 3 soru, `_PLANLAMA` temizliği | PROJE_DOSYASI_PLANI |

**Ortak kullanım oturumu:** öğrenci D10 tasarımdan sonra (Sağlamlaştırma'dan önce) editörün başına oturur; eksikler birlikte tek tek bulunur (her biri hata bildirimi kuralıyla BM'de doğrulanır) → düzeltme dalgası.
Sıra esnek: hoca yeni teslim tarihini söyler ve tarih yakınsa D10 hemen öne alınır (hocanın ilk gördüğü görünüm). Worker oturumu başına 2–3 madde (context dersi, Oturum 20). Her dalga: prompt → 2 worker → inceleme → strict (kilitsiz) → commit.
**Sonra konuşulacak fikirler (acele yok, 2026-11-28):** [YAPAY_ZEKA_YONU.md](YAPAY_ZEKA_YONU.md) — editörü yapay zekâ kullanırsa: Y1 beceri paketi, Y2 değerlendirme seti,
Y3 eleştirmen araçları, Y4 editör = inceleme masası, Y5 transkript, Y6 dış üreticiler, Y7 şablon + toplu üretim, Y8 referanstan görünüm. Öğrenciye 3 soru bekliyor (§6).
**İngilizce dil seçeneği (C68):** teslimden sonra, arayüz tasarımı (D10–D12) durulunca 1–2 dalga; ölçüm EKSIKLER C68'de.

**Rafta (öğrenci istemedikçe açılmaz):** C24 proje kilidi, C25 roller, C3 PIN, Fourier/SFX ses, HDR, Whisper altyazı, G61 kare geçmişi, G62 ikinci girdi, G33 GLSL dönüştürücü, RIFE ağır çekim, "Web animasyon katmanı" (.html/Three.js sahnesini arka plan tarayıcıyla kare numarasına göre kare kare çekme; teslimden sonra — 2026-11-28 konuşması: Three.js editöre gömülmez, dış kaynak olur).

---

## Kilometre taşları

| Taş | Tarih | Ne görülür |
|---|---|---|
| **M1 · Hocaya ilk gösterim** | ~2026-11-04 | Giriş/kayıt → video aç → 6 efekt, kaydırıcılarla canlı önizleme → preset CRUD (önizleme kartlarıyla) → paket CRUD → paketi zaman çizgisine bırak → Movie Maker tarzı dışa aktarma → kendi shader'ını yaz |
| **M2 · Kütüphane ve köprü** | Kasım sonu | 15–30 efektlik kütüphane, GLSL→SkSL dönüştürücü, ışık overlay'leri (VFX Factory), proje kaydetme, paket dışa/içe aktarma |
| **M3 · Final** | Aralık | Matematiksel SFX, katmanlar + chroma key + alfalı pişirme, cilalama, sunum |

---

## M1 dalgaları

| Dalga | Görev | Konu | Bağımlı | Durum |
|---|---|---|---|---|
| 1 | G01 | Kayıt formu (K-009) | — | ✅ |
| 1 | G02 | Efekt tabloları SQL + Entities | — | ✅ |
| 1 | G04 | `MyProject.Video`: ffprobe, FrameReader, FrameWriter + VideoSandbox | — | ✅ |
| 1 | G05 | `MyProject.Effects`: şema, zarf, derleme, zincir, 3 yerleşik efekt + EffectsSandbox + belirlenimlilik | — | ✅ |
| — | (sonra) | **Görsel tasarım aşaması** (K-028): login/kayıt formları + editör ekranlarının renk/düzen/ikon tasarımı, `UiTheme` üzerinden. M1'de ekranlar sade ama tam çalışır yapılır (G16, G08–G11 ertelenmez). Bilinen: kayıt formunda etiketler kutulara biniyor. **K-030 ile M1'e çekildi → G21–G24** (hocanın formları hariç) | G21 | 🔨 |
| 2 | G03 | DAL + BLL: yerleşik efekt senkronu (K-014), kullanıcı efekti/preset/paket CRUD, sahiplik, audit, `GetPackPlacementJson` (→ G06 `placePack` köprüsü), LibrarySandbox | G02, G05 | ✅ |
| 2 | G06 | `MyProject.Engine` çekirdeği (UI/DB/render yok, K-020/K-021): `ProjectDocument` (şema v1 + yükseltme, `idCounters`), `EditorSession` (9 komut, kendini tanıtan JSON Schema kaydı, atomik `Batch`, görüntüyle geri al/yinele + birleştirme K-026, `{code,message,hint,path}` hataları), `TimeMap` (K-024), `IEffectSource`, `DescribeProject`, atomik kayıt, EngineSandbox | G04, G05 | ✅ |
| 2 | G18 | **Renderer + vfxcli** (Engine üstüne): `Snapshot` → EffectChain (derlenmiş efekt önbelleği), `RenderFrame`, `Export` (ilerleme/iptal/ses), `tools/vfxcli`: `commands`, `catalog`, `apply`, `describe`, `frame`, `render`. (G05 notları: `TryParse`, `EffectChain.Fps = FrameRate.Value`, `PeekPixels` dispose) — prompt G06 incelemesinden sonra | G06, G17 | ✅ |
| 2 | G17 | **İçe aktarma çalışma kopyası** (K-023, `MyProject.Video`): `MediaImporter` — VFR→CFR, rotasyon, SAR, HDR→SDR (`zscale`+`tonemap`), kısa GOP, AAC 48 kHz; önbellek + ilerleme + iptal; açılışta ffmpeg yetenek kontrolü (`zscale`). Öğrencinin gerçek telefon klipleriyle (RISKLER "test klipleri") doğrulanır. + G04 incelemesinden: BOM yedeği (`-skip_initial_bytes`, RISKLER D7), `FrameReader`'a renk uzayı verilebilen aşırı yükleme (fazladan ffprobe yok). Kopya en fazla 1920x1080 | G04 | ✅ |
| 3 | G16 | `EditorForm`: video aç (G17 çalışma kopyası), `SKControl` önizleme (480p), oynat/durdur/kaydırıcı, geri al/yinele düğmeleri; form **yalnız** `EditorSession` komutu gönderir ve belgeyi çizer. Render iş parçacığı (K-025); son ~60 **efektsiz** kare önbelleği (RISKLER D5); doğrulama ekran dışı PNG (RISKLER G5) | G18 | ✅ |
| 3 | G07 | Şemadan otomatik parametre paneli + canlı önizleme + "Preset olarak kaydet" | G03, G16 | ✅ |
| 3 | G08 | Preset CRUD ekranı (liste, ara, ekle, düzenle, sil, uygula) | G03 | ✅ |
| 4 | G09 | Paket CRUD (`Packs` + `PackItems`, sıra, zaman kayması, şiddet) | G08 | ✅ |
| 4 | G10a | **Zaman çizgisi bileşeni** (K-029): `TimelineView` UserControl — cetvel, oynatma kafası, işaretler, efekt çubukları (satır = zincir sırası), video izi; seç/sürükle/kenar çek/dikey taşı/sil/M, yakınlaştırma, yapışma; bırakma olayı | G07, G09 | ✅ |
| 4 | G10b | **CapCut düzeni** (K-029): sol kütüphane paneli (Efektler/Presetler/Paketler, arama, sürükle kaynağı), EditorForm yeniden yerleşim, bırak → addEffect/placePack, boş durum metni | G10a | ✅ |
| 4 | G11 | Dışa aktarma diyaloğu (G18 `Export` üstüne: hedef dosya, çözünürlük, ses, ilerleme, kalan süre, iptal, bitince klasörü aç) | G07 | ✅ |
| 4 | G19 | **Güç kısmadan çıkma** (B-006, D8): `PowerThrottling` yardımcısı → UI, vfxcli, 10 sandbox, ffmpeg çocukları; uzun koşu testi. + G10b küçükleri: video izinde gerçek ad, boş metin, açılışta ölçeği videoya sığdır. 1080p 3 efekt 51,7 ms/kare, check.ps1 strict 109 sn | G10b | ✅ |
| — | (M1 sonu) | **Sağlamlaştırma günü** (öğrenci onayı): gerçek telefon klipleri (`testdata\`), uygulamayı elle 2–3 tur baştan sona, gerçek fareyle sürükle-bırak, dışa aktarırken başka pencereye geç, temiz makine kurulumu. + öğrenciye **mimari ve efekt matematiği özeti** | G12, G14, G15 | ⬜ |
| 5 | G12 | Shader editörü: Efektlerim CRUD + ShaderEditorForm (satır numaralı hata, şemadan kaydırıcı, örnek karede önizleme, 64/128 deneme render'ından 1080p ağırlık tahmini), `EffectTrial` (Engine) + `vfxcli check-effect`, kaydedilen efekt editöre kilitsiz yansır (`UserEffectSource.Replace`), ShaderUiSandbox (F-003, K-017). G14 ile paralel | G07, G19 | ✅ |
| 5 | G13 | +13 yerleşik T1 efekt (KATALOG.md'deki **M1** satırları): zoom punch, exposure pulse, parlaklık/kontrast/doygunluk, ton kaydırma, s-b/sepya, invert, blok glitch, scanline, dalga, vinyet, pikselleştir, film greni, letterbox (her biri tek .sksl, K-019). + **Altın kare testleri:** her efekt sabit test karesi + sabit ayarla render, kayıtlı PNG ile karşılaştırma (tolerans), `--update-golden` modu. G05 biter bitmez başlayabilir; iki worker'a bölünebilir | G05 | ✅ |
| 5 | G14 | Presetlerim kart ızgarası: 160x90 küçük resim (zarf tepesinde), üstüne gelince döngü; düzenlemede 320x180 canlı önizleme. `ThumbnailRenderer` (Engine, kendi tek iş parçacığı, son istek kazanır) + ortak `SampleFrame` (F-011). G12 ile paralel | G08, G19 | ✅ |
| 6 | G20 | **Oynatma kafası sağlamlaştırma:** Seek birleştirme (son istek kazanır), kafa istenen konumu gösterir (`TargetFrame`), oynarken 33 ms yenileme, Home/End; OnActivated gereksiz SetDocument yok. Ölçüm: 60 sürükleme → 60 ffmpeg yeniden başlatma, kafa 4,2 sn geç → hedef ≤ 15 ve ≤ 300 ms. BM ölçümü sonra: 12 yeniden başlatma, 63 ms | G12, G14 | ✅ |
| 6 | G21 | **Tasarım temeli (K-030):** koyu/açık tema (belirteçler, WCAG kapısı, settings.json, ana menüde geçiş), özyinelemeli `UiTheme.Apply` (koyu başlık çubuğu/kaydırma çubukları), kontrol kiti (RoundButton, CardPanel, ModernSlider, NumberBox, SegmentedTabs, ToggleSwitch, ColorSwatch), ThemeUiSandbox galeri, docs\TASARIM.md | G12, G14 | ✅ |
| 7 | G22 | Parametreler paneli (ItemInspector + ParamPanel: kart bölümleri, ModernSlider/NumberBox, birim tekrarı düzeltmesi, EnvelopeGraph = motorun zarf fonksiyonu) + Presets\ ve Packs\ ekranlarının tamamı kitle | G21 | ✅ |
| 7 | G23 | Editör tasarımı: araç şeridi + tema düğmesi, sekmeler, TransportBar, TimelineView yuvarlak çubuklar; **kütüphane kartları küçük resimli, efekt açık videonun karesinde** (ThumbnailSource, cover kırpma, kafa 1 sn durunca yenile) | G20, G21 | ✅ |
| 7 | G24 | Efektlerim (ayrıntı paneli + döngü önizleme + ağırlık), shader editörü (sözdizimi renklendirme, temalı hata listesi), dışa aktarma (RoundProgressBar, ToggleSwitch); kit düzeltmeleri (DangerText, açıkta kart kenarı) | G21 | ✅ |
| 8 | G25 | **Tasarım cilası** (G22–G24 incelemesinden): koyu temada yerli kaydırma çubukları (zaman çizgisi, kod kutusu, durum kutusu), devre dışı Ghost düğme metni, RoundTextBox/RoundSelect ↔ RoundInputBox tek kit kontrolü, preset düzenlemede çift zarf grafiği, CardPanel başlık eylemi köşesi; **kategori listesinin tek kaynağı** (Effects\EffectCategories: Darbe, Renk, Bozulma, Doku, Çerçeve, Işık, Genel) | G22–G24 | ✅ |
| 8 | G15 | Teslim README'si (kurulum, sorun giderme, ekran görüntüleri), docs\SUNUM.md (10 dk senaryo + hocanın soruları), tools\demo\ (vfxcli ile yedek demo çıktısı, ekran görüntüsü kopyalama), EFEKT_YAZMA kategori satırı. Kod yok; G25 ile paralel | G22–G24 | ✅ |

**Paralel yürütme notu (Dalga 1):** G04 ve G05 ikisi de `MyProject.sln`'ye proje ekler, aynı anda verilmez. Önerilen eşleşme:
**(G01 ‖ G04)** sonra **(G02 ‖ G05)**. Ya da dördü sırayla; her biri kısa. Dört prompt da K-018…K-022'ye göre günceldir (2026-10-22); G04 ayrıca RISKLER bulgularıyla v2.
Risk kaydı: **[RISKLER.md](RISKLER.md)** — her yeni görev promptu yazılırken ilgili satırlar oradan alınır.

**Paralel yürütme notu (Dalga 2):** **G03 ‖ G06 ‖ G17** üçü aynı anda. G03 ve G06 çözüme proje ekler: ikisinin promptunda
"eklemeden önce/sonra `dotnet sln list`" kuralı var. G17 çözüme dokunmaz. G18 promptu G06 incelendikten sonra yazılır.

**Neden vfxcli M1'de (K-020):** worker'lar WinForms'a tıklayamaz; G06'dan sonra her özellik (preset uygula, paketi yerleştir,
dışa aktar) önce `vfxcli` ile uçtan uca doğrulanır, sonra forma bağlanır. G07–G11 promptları buna göre yazılacak.

**Asla kesilmeyecek:** login/kayıt, G02, G03, G08 (CRUD). Zaman daralırsa kesme sırası: G14 → G12 → G13 → G11'de ses.

---

> Tüm efekt ve editör aracı adayları, teknik türleri ve taş atamaları: **[KATALOG.md](KATALOG.md)**.
> M2/M3 maddeleri oradan seçilir; motorun büyüme sırası KATALOG §C.

## M2 · Kütüphane ve köprü

### M2 Dalga 1 (2026-10-23, 9 worker paralel, Opus 5.5 medium; dosya sahipliği GOREVLER\_M2_ORTAK.txt)
| Görev | Konu | Durum |
|---|---|---|
| G26 | Proje kaydet/aç .vfxproj, son projeler, otomatik kayıt + kurtarma, dış değişikliği canlı yükleme (geri alınır), sourcePath ile yeniden içe aktarma | ✅ |
| G27 | Paket dışa/içe aktarma .pkt.json (gömülü preset + kullanıcı efekti, tek transaction, çakışma adlandırma), docs\PAKET_BICIMI.md | ✅ |
| G28 | blend add/screen/multiply + 4 ışık efekti (lightleak, shockring, speedlines, sparks), EFEKT_YAZMA güncel | ✅ |
| G29 | +12 efekt hareket/bozulma/bulanıklık (rotshake … motionblur) | ✅ |
| G30 | +12 efekt renk/doku/retro (strobe … dither) | ✅ |
| G31 | MCP sunucusu tools\vfxmcp (8 araç, render_frame görüntü döndürür) + McpSandbox, docs\MCP.md | ✅ |
| G32 | Sahne kesmesi (SceneDetector) + GIF + vfxcli scenes/--add-markers/--place | ✅ |
| G33 | GLSL/ShaderToy/ISF → SkSL dönüştürücü (lexer) + GlslImportForm | ⏸ rafa (yarım, commit dışı) |
| G34 | Zaman çizgisinde küçük resim şeridi + ses dalga formu | ✅ |
Sonraki dalga adayları: editörde "sahne kesmelerini işaretle" düğmesi (G26+G32 sonrası), paylaşılan galeri (DB), VFX Factory köprüsü, glow/bloom (çok geçiş), yazı/başlık overlay'i.

- GLSL/ShaderToy/ISF → SkSL yarı otomatik dönüştürücü (F-003, R-03, R-04)
- Hazır efekt kütüphanesi 15–30 efekt, kaynak/lisans sütunları (F-005)
- Işık overlay'leri: siyah zemin + add/screen (K-011, R-09)
- VFX Factory köprüsü (F-012): flaş/halka overlay'leri, SDF şekiller → SkSL (R-10), ortak paket JSON şeması
- Proje kaydetme: `Projects`, `TimelineEvents`
- Paket dışa/içe aktarma `.pkt.json` (F-008)
- **Proje dosyası = API:** `.vfxproj` (ProjectDocument JSON) kaydet/aç; dosya diskte değişince editör yeniden yükler
  (FileSystemWatcher) → Claude Code gibi ajanlar dosyayı düzenler, editör anında gösterir. Kullanıcı efekt klasörü de aynı şekilde
- **MCP sunucusu (F-014):** resmî C# SDK netstandard2.0 içeriyor (2.3.0, doğrulandı) → net48'de doğrudan `MyProject.Engine`'i kullanır;
  araçlar = komut kaydı + `describe` + `frame`. M2 sonu (zaman kalırsa), değilse M3
- Sahne kesmesi algılama (ffmpeg `select='gt(scene,0.4)'`) → kesme noktalarına paket önerisi
- Paylaşılan preset/paket galerisi: herkese açık/özel, arama, beğeni; roller + işlem kaydı (CRUD ve yetkiyi güçlendirir, F-016)

## M3 · Final
- Matematiksel SFX (NAudio), paket = görüntü + ses (F-006, R-06)
- Katmanlar, chroma key, alfalı pişirme (F-004, R-02)
- Efekt maskesi: efekt yalnız bir bölgede (M2'deki SDF şekilleri maske olarak — aynı altyapı)
- Müziğin vuruşuna yapıştırma: ses enerji tepeleri → "Darbe" paketini her vuruşa otomatik koy; zaman çizgisinde dalga formu
- LUT (.cube) desteği
- Geçiş efektleri (gl-transitions)
- (Deneysel) düğüm editörü (F-007), GPU önizleme
- Uygulama içi yapay zekâ asistanı (F-014): sistem promptu = `docs/EFEKT_YAZMA.md` + komut kaydı
- Parametre keyframe'leri (biçimde yeri var, K-021); OpenTimelineIO dışa aktarma (Resolve/Premiere'e aktarım)

---

## Teslim kontrol listesi (her teslimden önce)
- [ ] `dotnet build` 0 hata, uygulama temiz makinede açılıyor (ffmpeg yolu, SQL script sırası README'de)
- [ ] Demo akışı baştan sona 2 kez denendi
- [ ] Test kullanıcıları ve örnek kısa video hazır
- [ ] `_PLANLAMA/` klasörü **silindi**; teslim zip ile (`.git` verilmez) ya da geçmiş temizlenmiş depo
- [ ] `tools/` sandbox'ları, `check.ps1`, `CLAUDE.md`, `docs/` kalsın mı karar ver (geliştirici araçları; "mühendislik" olarak gösterilebilir)
- [ ] `KULLANICILAR_VE_SIFRELER.txt` teslim paketinde var mı/yok mu — hocanın isteğine göre
