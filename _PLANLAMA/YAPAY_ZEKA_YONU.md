# Yapay zekâ yönü — editörü insan değil yapay zekâ kullanırsa (2026-11-28, BM taslağı)

> Öğrencinin sorusu: "Editörümü insanlar elle kullanmaz; ben kendi yapay zekâma kullandırırım ya da başkaları yapay zekâlarıyla kullanır.
> Neler yapılabilir?" Bu dosya tartışma taslağıdır, karar değildir. Kararlar öğrenciyle konuşulduktan sonra YOL_HARITASI'na girer.

## 1. Bugün neredeyiz (koddan)
- Editör zaten yapay zekâya açık: `vfxmcp` 18 araç (komut uygula, kare çiz, contact sheet, dışa aktar, analiz: vuruş/sessizlik/LUFS/önemli anlar,
  lint, renk anahtarı tahmini), `vfxcli` aynı Engine, hatalar makinece okunur + "bunu mu demek istediniz". Asistan `.vfxproj`'a yazınca açık editör canlı yeniden yükler.
- Yapay zekâ **efekt de yazabiliyor** (`.sksl`, `check_effect` derleme + ağırlık tahmini). Bu çoğu rakipte yok: onlar hazır filtre uygular, biz yeni efekt üretiriz.
- Motor **belirlenimli** (aynı girdi = bayt bayt aynı çıktı). Yapay zekâ için büyük avantaj: sonucu tekrar üretilebilir, ölçülebilir, test edilebilir.

## 2. Dünyada ne var (2026 sonu, web taraması)
- Video MCP sunucuları kalabalık: ffmpeg saran yerel sunucular (ör. Kinocut, 206 araç, "ajan keser, sen onaylarsın"), barındırılan editörler (Descript, invideo),
  JSON → mp4 şablon servisleri (Shotstack, Creatomate), üretken modeller (Runway, fal.ai). DaVinci Resolve 21.1'e (Eylül 2026) yerleşik yapay zekâ asistanı geldi.
- Remotion (React ile kod-olarak-video) MCP sunucusunu bırakıp **Agent Skills**'e (ajana doğru kod yazdıran kural dosyaları) geçti — dikkat çekici sinyal:
  araç sayısından çok "ajana nasıl iyi kullanacağını öğretmek" işe yarıyor.
- Araştırma kıyasları: en iyi ajanlar gerçek kurgu görevlerinin ancak ~%27–30'unu çözüyor (Timeline-Bench 15/56, AgenticVBench ~%30).
  Darboğaz araç değil **muhakeme** (ne kesilir, ne zaman yeter). İyi sonuç veren yaklaşımlar: Kurgucu + Eleştirmen ajan döngüsü (EditDuet),
  izlenebilir plan → zaman çizgisi → render → yerel onarım (Crayotter), proje durumunu karşılaştırarak puanlama (TimelineBench).

**Çıkarım:** ffmpeg sarıcıları ile araç sayısında yarışmak anlamsız. Farkımız: (a) üretken, formülle yazılan efektler, (b) belirlenimlilik, (c) yapay zekânın
sonucu "görüp yargılaması" için araçlar. Gelecekteki model iyileşmesi en çok (c)'yi güçlü olan sistemlere yarar.

## 3. Yönler (her biri: ne, neden, büyüklük)

### Y1 · Ajan becerisi paketi (Agent Skill) — KÜÇÜK, en yüksek kaldıraç
Editörü kullanan herhangi bir yapay zekâya tek klasörlük "nasıl kullanılır" paketi: SKILL.md + tarifler (AMV, eğitim videosu, vlog kesme, darbe karesi),
kurallar (önce `analyze`, sonra plan, sonra komut, her adımda `render_frame`/`contact_sheet` ile bak, sonda `lint`), EFEKT_YAZMA özeti.
Neden: Remotion'un dersi; model ne kadar iyi olursa olsun, alanın inceliklerini (ışığa duyarlılık, okuma süresi, vuruşa kesme) öğretmek kalite getirir.

### Y2 · Kendi değerlendirme setimiz ("VFX-Bench") — KÜÇÜK-ORTA
20–30 görev (ör. "müziğin her ikinci vuruşunda flaş", "sessizlikleri kes, 60 sn'ye indir", "başlığa çizgi roman stili ver") + belirlenimli puanlayıcı
(proje JSON'u ve render edilmiş kare ölçümleri). Neden: "Opus 5.6 benim editörümde 5.5'ten ne kadar iyi?" sorusunu ölçer; ajanların takıldığı yerler
araç/belge düzeltme listesini KENDİLİĞİNDEN verir. Belirlenimli motor sayesinde ucuz. Okul sunumu için de çok güçlü malzeme.

### Y3 · Görme ve yargılama araçları (Eleştirmen) — ORTA
Ajan sonucu ölçülebilir ölçütlerle değerlendirsin: yazı okunabilirliği (arka planla kontrast, güvenli alan, ekranda kalma süresi ≥ okuma süresi),
hareket/flaş yoğunluğu, kesme ritmi müzikle uyumlu mu, önce/sonra karşılaştırma şeridi, bir zaman aralığının kısa film şeridi.
Yanına "Eleştirmen" rolü tarifi (Y1'de): ikinci ajan render'a bakıp not yazar, kurgucu düzeltir. Mevcut `lint` + `moments` bunun tohumu.

### Y4 · Editör = inceleme masası (insan onaylar) — ORTA-BÜYÜK, tasarım dalgalarını etkiler
İnsan elle kurgu yapmayacaksa arayüzün işi değişir: **yapay zekânın yaptığını göstermek ve onaylatmak.**
- Değişiklik farkı: asistanın son komut grubu zaman çizgisinde vurgulu; "kabul / geri al" (tek geri al adımı zaten var).
- Zaman çizgisine yorum iğnesi ("burada çok hızlı") → asistan MCP ile okur (`read_notes`) ve düzeltir.
- Sürümler / A-B varyantları: "3 farklı kurgu yap" → yan yana izle, birini seç.
- Karar günlüğü: her kesmenin/efektin NEDENİ (planla birlikte saklanır).
NOT: D9'da koyduğumuz "motor↔arayüz eşliği" kuralı bu bakışla yeniden yorumlanabilir: her yetenek arayüzde **görünür ve incelenebilir** olmalı;
her birine elle düzenleme kontrolü şart olmayabilir. Okul için elle düzenleme yine gerekli (hoca arayüzü değerlendirir) → kural şimdilik aynen kalsın.

### Y5 · Konuşmayı anlamak (transkript) — ORTA
Bugün yapay zekâ videoyu "duyuyor" ama yalnız vuruş/sessizlik/ses yüksekliği olarak; **kelimeleri bilmiyor.** Konuşmalı videoda (vlog, eğitim, röportaj)
kurgunun yarısı kelimeyle yapılır ("ııı"ları kes, en iyi cümleyi seç, kelime kelime altyazı). Yerel Whisper (whisper.cpp, MIT) → `analysis.json`'a kelime
zamanları. Şu an "Rafta"; yapay zekâ yönü seçilirse rafın en önemli maddesi bu.

### Y6 · Orkestra şefi: dış üreticilerin çıktısını bitirmek — ORTA
Üretken video/görsel/ses (Runway vb.), TTS seslendirme, yapay zekâ müziği, Three.js/Remotion animasyonları (C67) → editörde katman, efekt, zamanlama,
son dokunuş. Gerekenler: şeffaf video içe aktarma (C67, D11'de), varlık kökeni/lisans bilgisi (hangi model, hangi istem), üretilen dosyanın dondurulması
(belirlenimlilik: yeniden üretmek yerine dosyayı sakla).

### Y7 · Şablon + toplu üretim — KÜÇÜK-ORTA
Projede değişken (`{{baslik}}`, `{{logo}}`, `{{muzik}}`) + CSV/JSON veri → 50 video. Preset/paket altyapısı var. Başkaları için en kolay satılan kullanım
(sosyal medya ajansı, okul kulübü duyuruları).

### Y8 · Bakışa göre efekt (referanstan görünüm) — ORTA, VFX öğrenmesine uygun
"Bu karedeki gibi renkler" → yapay zekâ referans kareye bakar, renk eşleme (histogram/LUT) ya da yeni `.sksl` yazar, render edip ölçüyle karşılaştırır.
Öğrencinin shader öğrenme hedefiyle örtüşür: yapay zekânın yazdığı formülü açıklamalı okuyabilir.

## 4. Dürüst uyarılar
- "İnsan kullanmaz" yarı doğru: elle kurgu azalır ama **yargı ve onay insanda kalıyor** (kıyaslar %30). Arayüz ölmez, rolü değişir (Y4).
- Okul teslimi önce: hoca WinForms arayüzü + katmanlar + veritabanını değerlendirir. Teslim kapsamı korunmalı; yön değişikliği teslim sonrası büyür.
- "Başka insanlar" kim? Kurulum zorluğu (SQL Server, .NET 4.8, Windows) dağıtımın önündeki asıl engel. Hedef kitle seçilmeden Y7/dağıtım işleri ölçülemez.
- Tahmin değil ölçüm: Y2 olmadan "yapay zekâ editörü iyi kullanıyor" iddiası kanıtsız kalır.

## 5. BM önerisi (sıra)
1. **Y1 + Y2** (küçük, hemen değer): beceri paketi + 20 görevlik değerlendirme seti. Sonuçlar diğer her şeyin önceliğini belirler.
2. **Y3** (eleştirmen araçları) — Y2'de ajanların en çok düştüğü yere göre.
3. **Y5** transkript (raftan indir) ve **C67** şeffaf video (D11'de zaten var).
4. Teslimden sonra: **Y4** inceleme masası (tasarım dalgasıyla birlikte düşün), Y6, Y7, Y8.

## 6. Öğrenciye sorular
- "Başka insanlar" kim: Türkçe içerik üreticileri mi, okul/kulüp mü, geliştiriciler (açık kaynak) mı?
- Proje teslimden sonra açık kaynak olacak mı? (Dağıtım, lisans ve kurulum işlerini belirler.)
- D10–D12 tasarım dalgaları elle kurgu için mi cilalanacak, yoksa inceleme masasına (Y4) mı kaysın?

## Kaynaklar (web, 2026-11-28)
- https://github.com/KyaniteLabs/mcp-video · https://www.tella.com/blog/best-mcp-servers-for-video-editing · https://rend.ai/blog/best-mcp-servers-for-video
- https://remotion.dev/docs/ai/ · https://www.digitalapplied.com/blog/video-as-code-remotion-agentic-generation-2026
- https://arxiv.org/pdf/2609.35143 (Timeline-Bench) · https://neurips.cc/virtual/2026/166886 (TimelineBench) · https://arxiv.org/pdf/2605.27705
- https://arxiv.org/pdf/2610.28346 (Auto-Director) · https://arxiv.org/pdf/2610.37690 (Cassette-Editor)
- Not: arama özetlerinden; makalelerin tamamı okunmadı, sayılar alıntılanmadan önce kaynağından doğrulanmalı.
