# Düzeltme turu 1 — kullanılabilirlik (2026-12-16, BM)

Kaynaklar: öğrencinin kullanım notları (16.12), dış LLM raporu `C:\Herself\fang-yuan\_PLANLAMA\EDITOR_RAPOR_2026-12-16.md` (BM doğruladı),
BM ölçümü `olcum\param_tarama_2026-12-16.tsv` (aracı: `deneme_kodu\param_tarama.cs`). Öğrenci kullandıkça bu listeye ekler.

## A. Keyframe (öğrenci: "inanılmaz eziyet")
- A1 **Kök neden:** efektte ◇ Keyframe yalnız Güç + Karışım + ÖNCEDEN anahtarlı parametrelere anahtar koyar (`TimelineView.Tools.cs:105`);
  yeni efektte parametreler ve maske hiç anahtarlanmaz → her ayar tek tek. **Düzeltme:** efektte bütün sayı parametreleri + maske (varsa) anahtarlansın.
  Sonrası zaten CapCut gibi: anahtarlı yolda kafayı kaydırıp değer değiştirince anahtar kendiliğinden düşer (`PropertyEdit.cs:44`).
- A2 "Otomatik keyframe" düğmesi kapalı başlıyor ve görünmüyor → ilk anahtar konunca kendiliğinden açılsın ya da durumu denetçide görünsün.
- A3 Eğri (hız) seçimi yalnız ◆ sağ tık menüsünde → seçili anahtar için denetçide görünür "Eğri" satırı (galeri popup'ı var: `EasingPopup`).
- A4 MOTOR_ARAYUZ_ESLEME §keyframe: Karışım satırında ◆ yok, yazı kaydırıcılarında ◆ yok → yeniden doğrula, kalanları kapat.

## B. "Bir değerden sonra çalışmıyor" — ölçüm (373 parametre, 320×180, öteki ayarlar varsayılan)
- B1 **Moda bağlı parametreler (asıl kullanıcı sorunu):** 18 parametre o anki seçimde HİÇ etkisiz, çünkü yalnız başka bir modda çalışıyor:
  flash cx/cy (Şekil = Işınsal), lightleak sx/sy/dir (Kaynak = Nokta), radialburst dotSize (Biçim = Halftone), sc_kutupsal wrap/radius (Yön = Daireyi aç),
  sc_oluklucam dalga genliği/sıklığı (Biçim = Dalgalı), sc_gravur cx/cy (Teknik = Sarmal), gradient centerY (Tür ≠ Doğrusal), sc_uzatma/sc_kademelibulanik cy (açı 0°'de).
  **Düzeltme:** efekt biçimine `@showIf "shape=1"` (ya da `@enableIf`) → denetçi o modda olmayan satırı gizler/soluk gösterir + "yalnız Işınsal'da" notu.
  EFEKT_YAZMA.md'ye kural; check-effect "hiç etkisiz parametre" uyarısı.
- B2 **Aralığın sonu ölü (min/max fazla geniş):** bounce damping > 14 · edges threshold > 0,25 · sc_sikistirma quality > 80 · sc_yansima reach > 0,72 ·
  sharpen limit > 0,24 · strobe strength > 0,7 · tiltshift band > 0,4 · mirror axis > 0,6 (eksen seçimse @choice olmalı).
  **Düzeltme:** 1080p + gerçek kare ile yeniden ölç, max'ı daralt ya da formülü genişlet (kaydırıcının her yeri bir şey yapmalı).
- B3 Aralığın başı ölü (doğrulanacak, test görüntüsüne bağlı olabilir): colorkey softness < 0,4, lightleak strength < 0,3, sc_kabartmadoku distortion < 0,5,
  sc_kagit displacement < 0,5, sc_uzatma falloff < 0,5, sc_yansima falloff < 0,3, sc_konturlar softness < 0,7, sc_sikistirma blockSize.
  (dither/konturlar/karatahta/suluboya px parametreleri düşük çözünürlük yanılgısı: 1080p'de yeniden ölçülecek.)
- B4 Kalıcı test: tarama EffectsSandbox'a girsin (yeni efekt eklenince ölü aralık KALDI versin).

## C. "Göster" düğmesi
- C1 Değeri kendisi gezdiren "Göster" yalnız efekt denetçisinde (`ItemInspector.cs:211`). Geçiş, üretici, yazı ve klip denetçilerinde yok → hepsinde açılsın.
  (Seçim/renk satırlarında yok, doğru; Güç/Karışım satırına da eklensin.)

## D. Efekt listesi
- D1 Favoriler (★, listenin üstünde "Favoriler" grubu; kullanıcı başına kayıt).
- D2 Kategori başlıkları katlanabilir (▸/▾), durum hatırlanır.

## E. Dış rapordan doğrulanan hatalar
- E1 `addEffect` şeması "medya varsa süreden küçük olmalı" diyor (`EffectCommands.cs:78`); davranış G76'da zaman çizgisi sonuna geçti → açıklama düzelt.
- E2 Çince/Japonca yazı kutu çıkıyor, uyarı yok (FontLibrary/TextRenderer'da yedek font da eksik glif denetimi de yok) → eksik glif uyarısı + sistem yedek fontu.
- E3 glow beyaz yüzde tüm kareyi sütlü yapıyor (doğrulanacak; T4 "boyut süzgeci").
- E4 **Uygulama kapanınca süreç ölmüyor:** pencere kapandı, MyProject.UI.exe arka planda yaşıyor (16.12, PID 28280, pencere başlığı boş) → derlemeyi kilitliyor. Kök neden bulunacak (ön plan iş parçacığı / ffmpeg / Job Object).

- E5 **Strict 16.12'de yakalandı (G76'dan):** "sona kadar" (untilEnd) efekt Ctrl+D ile çoğaltılınca kopya zaman çizgisinin sonuna (90000 ms) konuyor,
  G76'nın yeni sınırı reddediyor ("startMs … küçük olmalı, verilen 90000"). Kopyala/yapıştır çalışıyor, yalnız Ctrl+D. Çoğaltma, sona kadar efektin kopyasını
  aynı başlangıca (ya da üstteki boş ize) koymalı. EditorUiSandbox G63 bölümü KALDI veriyor.

## F. Motorda olup arayüzde olmayanlar
- Komut düzeyi (61 komut): yalnız `addSfx`, `placeSfxOnCuts`, `snapCutsToBeats` (T2b planlı) ve `setWord` arayüzde yok.
- Argüman düzeyinde `MOTOR_ARAYUZ_ESLEME.md`'de ~40 "YOK" var (D9 tarihli; bir kısmı kapanmış olabilir): klibe bağlı efekt, efektte "sona kadar",
  ses klibi fade, Ken Burns miktar/yön, yazı gölge/kutu/harf aralığı/satır yüksekliği, kamera sarsıntısı, tuval arka plan rengi, işaret adı,
  modülatör ayrıntıları (vuruş eğrisi, LFO şekli), placeOnBeats ofset/paket, cutSilences eşikleri. → tabloyu yeniden doğrula, kullanımı engelleyenleri kapat.

## G. Dış rapordan bu tura alınan küçük işler (öğrenci onayı 2026-12-16)
- G1 **Alfa video / PNG dizisi içe aktarma:** alfalı webm/mov (ProRes 4444) + `kare_%04d.png`; MediaImporter alfayı atmasın (`MediaImporter.cs:230`). Önce gerçek alfalı dosyayla doğrula.
- G2 **Vuruş birimi:** zaman alan argümanlarda `"beat:3.5"` (müzik analizinin vuruş ızgarasından ms'ye çevrilir; analiz yoksa anlaşılır hata + `analyze` önerisi).
- G3 = E1 (`addEffect` açıklaması) · G4 = E2 (Çince/Japonca eksik glif uyarısı + yedek font) · G5 = E3 (glow beyaz alanda sütlü: önce ölç, sonra parlaklık eşiği/boyut süzgeci).
- G6 **vfxcli tanıtımı:** `render --gpu` (1080p 5 efekt: CPU 172 ms → GPU 18 ms, G54) ve `--height 480` taslak; dış LLM bunları bilmediği için "editör yavaş" sonucuna vardı.
  `TICARI\VFXCLI_LLM_PROMPTU.md` + `vfxcli help` metnine eklensin.

## Dış raporun büyük önerileri (bu turda değil; yol haritası kararı öğrencinin)
Vuruş birimi + `addShot`, alfa video/PNG dizisi, derinlik/özne ayırma, yüz koruma, GPU/taslak modu, impactSequence, setLook. BM görüşü: alfa video küçük ve
hemen yapılabilir; vuruş birimi + addShot T2'ye uyar; derinlik/yüz modeli lisans + boyut kararı ister.
