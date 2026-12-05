# Video Efekt Editörü — tanıtım metni

> Başka bir yapay zekâya ya da bir insana projeyi tanıtmak için. Kısa sürüm insana, uzun sürüm LLM'e (bağlam olarak yapıştır).
> Sayılar 2026-12-06 durumudur (son commit 1800e88).

---

## Kısa sürüm (bir kişiye, ~1 dakika)

Okul projem için **Video Efekt Editörü** adında bir Windows masaüstü uygulaması yapıyorum. Ders bir giriş-kayıt sistemi ve
veritabanı işlemleri (ekle/listele/düzenle/sil) istiyordu; ben bunun üstüne **matematikle üretilen görsel efektleri videolara
uygulayan** bir editör kurdum.

Her efekt, ekrandaki her piksel için çalışan küçük bir formül (shader): "bu noktanın rengi = konuma, zamana ve ayarlara göre şu".
Sarsıntı, flaş, glitch, VHS, CRT, ışık patlaması, renk anahtarı (yeşil perde silme) gibi **94 efekt, 25 geçiş, 8 üretici**
(gradyan, plazma, aurora gibi videosuz arka planlar) var. CapCut'a benzer bir ekranda video açıyorsun, efekti zaman çizgisine
sürüklüyorsun, kaydırıcılarla ayarlıyorsun, anında önizliyorsun ve mp4 olarak dışa aktarıyorsun. Ayarladığın efektleri
**preset**, birkaç efektin zamanlı dizisini **paket** olarak veritabanına kaydedebiliyorsun. Müziğin vuruşlarını bulup efekt ve
geçişleri vuruşlara yerleştirebiliyor, sessiz yerleri kesebiliyor, hız rampası / kare dondurma / ters oynatma yapabiliyor.
İstersen kendi efekt formülünü yazıp hemen deneyebiliyorsun.

Bir de şu var: editörü yalnız fareyle değil **komutlarla** da kullanmak mümkün; yapay zekâ asistanları (ör. Claude) projeyi açıp
komut gönderebiliyor, kareyi görüp dışa aktarabiliyor.

Projeyi yapay zekâyla birlikte geliştirdim: bir "başmühendis" yapay zekâ planlıyor ve inceliyor, "işçi" yapay zekâlar kodu yazıyor,
ben fikirleri, öncelikleri ve kararları veriyor, kullanıp hataları buluyorum.

---

## Uzun sürüm (bir LLM'e bağlam olarak)

```
Aşağıda okul projem "Video Efekt Editörü"nün özeti var. Bunu okuyup projeyi anlamanı, sonra sorularımı buna göre
yanıtlamanı istiyorum. Kodu görmüyorsun; bilmediğin ayrıntıyı tahmin etme, bana sor.

## Ne
Windows masaüstü video efekt editörü. Matematikle tanımlanan görsel efektleri (SkSL shader) videolara uygular, önizler,
mp4 olarak dışa aktarır. Okul dersi giriş/kayıt + CRUD istiyordu; proje bunun üstüne büyüdü. Ben 2. sınıf bilgisayar
programcılığı öğrencisiyim; VFX/shader matematiğini öğrenmek de amacım (shader dilini bilmiyorum, sıfırdan öğreniyorum).

## Teknoloji
- C# WinForms, .NET Framework 4.8 (C# 7.3), SQL Server, x64.
- Çizim/efekt: SkiaSharp 3.116.1, efektler SkSL (Skia'nın shader dili; GLSL'e benzer) — CPU'da belirlenimli render,
  önizleme ve dışa aktarmada isteğe bağlı GPU.
- Video: ffmpeg/ffprobe süreçleri, ham BGRA kareler boru (pipe) üzerinden.
- JSON: Newtonsoft.Json. Ses analizi (vuruş, sessizlik, ses yüksekliği LUFS) kendi kodumuz.

## Mimari (katmanlı)
Entities ← Helpers ← DAL ← BLL ← UI      (giriş, kullanıcı, preset/paket CRUD; hocanın kılavuzundaki yapı)
UI → Engine → Effects, Video             (Engine: proje belgesi + komutlar + geri al/yinele + render; arayüz ve DB bilmez)
- MyProject.Effects: efekt motoru (shader derleme, parametre şeması, zarf, zincir). DB ve ffmpeg bilmez.
- MyProject.Video: ffmpeg süreçleri, içe aktarma (telefon videosu döndürme, değişken kare hızı, HDR→SDR).
- MyProject.Engine: ProjectDocument (JSON .vfxproj) + EditorSession komut katmanı (58 komut: addEffect, setKeyframe,
  setMask, applySpeedRamp, placeTransitionsOnBeats, cutSilences …). Her kullanıcı eylemi bir komuttur → tek tek geri alınır.
- tools\vfxcli (komut satırı) ve tools\vfxmcp (MCP sunucusu): aynı komutlar yapay zekâ asistanları için.
- tools\*Sandbox: 14 konsol test programı; check.ps1 hepsini koşar (derleme + test + hız kapısı: 1080p CPU ≤ 100 ms/kare).

## Özellikler
- Giriş / kayıt / roller (Admin, User) / parola politikası ve sıfırlama / denetim kaydı (audit log).
- CapCut benzeri editör: solda kütüphane, ortada önizleme, sağda denetçi, altta çok izli zaman çizgisi. Koyu ve açık tema.
- 94 yerleşik efekt (darbe, renk, bozulma, doku, çerçeve, ışık; 29'u MIT lisanslı shaders.com'dan uyarlandı),
  25 geçiş, 8 üretici katman (gradyan, plazma, aurora, gürültü, lens parlaması…; videosuz proje de olur).
- Her efektte zarf (yükseliş · tutma · sönüm), Güç, karışım modu, tohum; parametrelere keyframe (◆), efekte ve klibe maske.
- Klipler: kes/kırp, dönüşüm (konum/ölçek/dönme), Ken Burns, hız rampası, kare dondurma, ters oynatma, darbe karesi
  (kare dondurma + çizgi roman efekti + radyal patlama), renk anahtarı (arka planı kaldır, damlalık).
- Yazı katmanı: stiller (çizgi roman "POW" dahil), kelime kelime altyazı, SRT içe aktarma.
- Modülatörler: bir parametreyi LFO, gürültü, müzik vuruşu ya da ses seviyesiyle otomatik oynatma.
- Müzik analizi: vuruş/BPM, sessizlik, LUFS; "vuruşlara efekt/geçiş yerleştir", "sessizlikleri kes", platform boyutu (9:16 vb.).
  Vuruş bulma, kodla üretilen sentetik müzik senaryolarına karşı puanlanarak test ediliyor.
- Preset ve paket CRUD (veritabanında), paket dışa/içe aktarma; Kütüphanem; kendi efektini yazma (kod editörü,
  satır numaralı hata, 1080p ağırlık tahmini).
- Proje kaydet/aç, otomatik kayıt + kurtarma, geçmiş paneli, komut kutusu, önce/sonra karşılaştırma.
- Dışa aktarma: çözünürlük, kalite, ses, ilerleme, iptal.

## İlkeler
- Belirlenimlilik: aynı girdi + ayar + zaman = bayt bayt aynı çıktı (rastgelelik tohumdan).
- Formda iş mantığı yok; form komut gönderir, sonucu çizer.
- Her şey metin/JSON: proje dosyası, efekt (.sksl tek dosya), paket — insan ve yapay zekâ aynı biçimi kullanır.

## Nasıl geliştirildi
Ekim 2026'dan beri, yapay zekâ ekibiyle: bir başmühendis yapay zekâ (Claude Opus) plan yapar, görev yazar, inceler ve
test eder; işçi yapay zekâlar (Claude Sonnet) kodu yazar; ben fikir, öncelik ve kararları veririm, editörü kullanıp hata
bulurum. İş "dalgalar" hâlinde ilerliyor (D1…D9 bitti). Giriş/kayıt kodunu hocanın kılavuzuna göre başka bir LLM ile ben yazdım.

## Sırada
Kalan arayüz eksikleri (D9-2 parti 2) → motion grafik (şekil katmanı, harf harf yazı animasyonu, şeffaf video içe aktarma)
→ görünüm (LUT, hareket bulanıklığı, dikey videoda bulanık dolgu) → arayüz tasarım turu → sağlamlaştırma → teslim.
```
