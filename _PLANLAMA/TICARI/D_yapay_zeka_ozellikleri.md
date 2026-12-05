# D — Yapay zekâ özellikleri: telefon uygulaması için araştırma (2026-12-06)

Yöntem notu: Aşağıdaki iddialar web aramasıyla bulundu; **[DOĞRULANMADI]** etiketi, kaynakta bulamadığım ya da kendi tahminim olan şeyleri gösterir. Telefon hız rakamlarının çoğu tahmindir; gerçek cihazda ölçülmeden karar verilmemeli.

## 0. Tek paragraf sonuç

Hat şu: **Silero VAD (cihazda) + cihazda Whisper tabanlı kelime zaman damgalı transkript + (İngilizce için) sözcük düzeyinde dolgu sözcüğü bulma + kural tabanlı kesim/efekt.** Türkçe dolgu sözcüğü için hazır, ticari kullanıma açık bir model/veri seti **yok**; en gerçekçi yol "ASR'den gelen aday + kısa akustik doğrulama" ve MVP'de önce İngilizce, Türkçede ise yalnızca *uzun, sessiz-olmayan ve ses perdesi sabit* aralıkları (ıııı/eee) enerji+VAD kuralıyla yakalamaktır. LLM gerektiren iş (Shorts için öne çıkan an) MVP'de buluta değil **önce sezgisel puanlamaya** dayanmalı; LLM isteğe bağlı ve kullanıcı başına kuruş altı tutulmalı.

---

## 1. Dolgu sözcüğü kesme

**Sorun:** Whisper "temiz" çıktı üretmeye eğitildiği için um/uh gibi sözcükleri çoğunlukla atlar. Ölçüm: engelli/aksanlı konuşma çalışmasında Whisper'ın dolgu yakalama oranı 0,408 iken Speechmatics 0,841 ([arXiv 2503.06924](https://arxiv.org/pdf/2503.06924)).

**Yöntemler (en ucuzdan pahalıya):**

1. **"Verbatim" istem hilesi (initial prompt):** İstemi "Umm, let me think like, hmm... Okay, here's what I'm, like, thinking." gibi dolgulu bir metinle başlatmak Whisper'ı dolguları yazmaya iter. OpenAI'nin kılavuzu bunu önerir ([Whisper prompting guide](https://developers.openai.com/cookbook/examples/whisper_prompting_guide)); topluluk raporları **tutarsız** olduğunu söylüyor ([whisper discussions #1174](https://github.com/openai/whisper/discussions/1174), [HF tartışması](https://huggingface.co/spaces/openai/whisper/discussions/30)). Bedava ama güvenilmez; whisper.cpp'de `--prompt` ile kullanılabilir. Küçük modellerde (tiny/base) etkisi daha zayıf olur **[DOĞRULANMADI, beklenti]**.
2. **CrisperWhisper:** Verbatim ASR, dolguları ayrı yazar, kelime zaman damgaları için ayarlı belirteç + DTW; yazarlar ortalama sınır hatası ~30 ms (okunmuş) / ~41 ms (konuşma) diyor (üretici iddiası) ([GitHub](https://github.com/nyrahealth/CrisperWhisper), [arXiv 2408.16589](https://arxiv.org/abs/2408.16589v1)). **Diller:** 1.0 yalnız İngilizce/Almanca; 2.0 çok dilli ama değerlendirme İngilizce/Almanca insan etiketli, kalan 8 dil sentetik ([HF CrisperWhisper 2.0](https://huggingface.co/nyralabs/CrisperWhisper2.0_small)). **Lisans:** ağırlıklar ticari-olmayan (CC-BY-NC / Nyra Health Non-Commercial Research License), kod MIT; **reklamla gelirli uygulamada ticari lisans gerekir** → MVP için engel. Boyutlar large/medium/turbo/small var; cihazda `small` bile zor.
3. **Kelime zaman damgası kaynağı:** whisper.cpp'nin DTW token zaman damgası (cross-attention), WhisperX (VAD + wav2vec2 zorlamalı hizalama; sunucu/Python, PyTorch), MMS/wav2vec2 CTC hizalama (torchaudio `MMS_FA`, ~1100 dil, Türkçe Latin yazı olduğu için çalışır; ama `forced_align` torchaudio 2.8'de kullanımdan kaldırıldı) ([torchaudio öğretici](https://docs.pytorch.org/audio/stable/tutorials/forced_alignment_for_multilingual_data_tutorial.html), [WhisperX](https://arxiv.org/abs/2303.00747)). whisper.cpp DTW ile WhisperX arasında milisaniye karşılaştırması **bulamadım [DOĞRULANMADI]**. Genel bilgi: ham Whisper zaman damgaları sessizlik/dolguyu kelimeye yedirir (CrisperWhisper makalesi de bunu belirtir), bu da **kesim sınırında hatalı kesime** yol açar.
4. **Akustik dolgu sınıflandırıcıları:** [PodcastFillers](https://podcastfillers.github.io) (Adobe; 85.803 olay, ~35 bin "uh/um"; [Interspeech 2022](https://arxiv.org/abs/2203.15135)). **Lisans: veri ve ek açıklamalar araştırma amaçlı, ticari kullanım yasak** ([Zenodo](https://zenodo.org/records/7121457)); ses SoundCloud CC-BY/SA/ND karışımı. Üzerinde eğitilmiş küçük CNN'ler var (ör. ~75 bin parametreli "Wren", [HF](https://huggingface.co/rafay99-epic/crisp-models), GPL-3.0 kod, ağırlık lisansı belirsiz) — **ticari kullanım için güvenilmez**. Mimari fikir (VAD → aday → küçük sınıflandırıcı) serbestçe kullanılabilir; veriyi kendin üretmelisin.
5. **wav2vec2/MMS hizalama:** Dolgu sözcüğünü transkripte "ııı" olarak ekleyip zorlamalı hizalarsan sınır alınır; ama bu, dolgunun transkripte zaten bulunmasını varsayar.

**Türkçe dolgu sözcüğü ("ıı, eee, hmm, şey, yani"):**
- Hazır, ticari kullanılabilir **model veya etiketli veri seti bulamadım** [DOĞRULANMADI = yok olduğunu kanıtlayamam]. En yakın: Mozilla Common Voice Spontaneous Speech 2.0 Türkçe (CC0, ~1 saat, 8 konuşmacı, `<disfluency>` etiketi) ([Mozilla Data Collective](https://datacollective.mozillafoundation.org/datasets/cmj8u48h10069nxzpo6tghopr)) — çok küçük ama sıfır maliyetli başlangıç.
- "şey", "yani", "hani" **sözcüksel dolgu**: ASR zaten yazar, kesmek kelime listesiyle yapılır (ama bağlama bağlı: "yani" bazen anlamlı). "ıı/eee/hmm" **sesli duraklama**: ASR çoğunlukla yazmaz; akustik olarak "yumuşak, uzun, sabit perdeli ünlü, enerjisi konuşmadan düşük, ASR'nin kelime boşluğuna denk gelen" bölge.
- **Kendi sınıflandırıcın:** Boşluk-ünlü bölgelerini bulan kural (ASR kelime boşluğu > 250 ms, VAD "konuşma" der, F0 varyansı düşük, spektral düzlük düşük) + küçük CNN. Tahmini veri: 3–5 bin pozitif örnek, sınıf başına 1–2 saat etiketli ses; 20–30 podcast/vlog bölümü elle etiketlenerek ~1–2 haftada çıkar **[tahmin]**. Başlangıç için İngilizce PodcastFillers ile *araştırma amaçlı* ön eğitim yapıp Türkçe ince ayar düşünülebilir ama ticari dağıtımda veri lisansı sorunu doğurur → yalnız kendi verinle eğit.

**Kesim sonrası doğal geçiş:** Konuşmada kesimler sıfır geçişte (sıfır genlik kesişiminde) yapılmalı; ön/arka 5–15 ms'lik çapraz geçiş tıklamayı bitirir. J/L kesim (ses videodan 80–200 ms önce/sonra) bunu daha doğal yapar ama dolgu kesiminde ses kesilirken görüntü sıçraması kalır → hafif zoom (%105–110) ile "jump cut" maskeleme yaygın; sayılar **kural-of-thumb [DOĞRULANMADI]**.

---

## 2. Sessizlik kesme

- **Enerji eşiği:** hızlı, ama oda gürültüsünde/nefeste yanlış pozitif; sabit eşik farklı mikrofonlarda bozulur. LUFS/RMS göreli eşik (kaynağın gürültü tabanı + 6–10 dB) daha iyi.
- **Silero VAD:** sinir ağı, MCC 0,72 vs WebRTC 0,41 ([arXiv 2601.17270](https://arxiv.org/html/2601.17270v1)); Picovoice (rakip, taraflı) 5% FPR'de Silero %87,7, WebRTC %50 TPR ([Picovoice](https://picovoice.ai/docs/benchmark/vad/)). Silero gürültüde "düşük geri çağırma" (konuşmayı kaçırır), WebRTC "düşük kesinlik" (gürültüyü konuşma sanar). ONNX ~2 MB sınıfı, MIT lisans **[DOĞRULANMADI — repo lisansı doğrudan kontrol edilmeli]**.
- **Öneri:** Silero VAD olasılığı + enerji eşiği **birlikte**; eşik histerezisi (başlangıç 0,5 / bitiş 0,35).
- **Pay (padding)** başlangıç değerleri **[öneri, ölçülmeli; kaynağa dayanmaz]:** konuşma öncesi 80–120 ms, sonrası 150–250 ms; bırakılacak en kısa sessizlik 250–400 ms ("doğal duraklama" kalsın); en kısa tutulan konuşma parçası 150 ms. Telefondaki "sert/yumuşak" ayarı bu parametre setiyle sunulabilir.

---

## 3. Cihazda konuşma tanıma

| Seçenek | Türkçe | Not |
|---|---|---|
| whisper.cpp tiny/base/small (q5/q8) | Var | MIT; Türkçe tiny ve base kötü |
| Moonshine (v2) | **Yok** (EN, ES, DE, ZH, JA, KO, VI, TL, UK, AR) ([GitHub](https://github.com/moonshine-ai/moonshine)) | MIT, mobil destek, çok hızlı, yalnız İngilizce için ideal |
| Parakeet TDT 0.6B v3 | **Yok** (25 Avrupa dili, Türkçe listede değil) ([HF](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3)) | CC-BY-4.0, kelime zaman damgası var, ~600M param (2–3 GB sınıfı) — telefona ağır |
| Android SpeechRecognizer / ML Kit GenAI Speech | Türkçe beta yerel ayar olarak listelenmiş ([ML Kit](https://developers.google.com/ml-kit/genai/speech-recognition/android)) | Cihaz/OEM'e bağlı, dosya transkripsiyonu için tasarlanmamış, kelime zaman damgası garantisi yok |
| Apple SpeechAnalyzer (iOS 26) | Çalışma anında `supportedLocale` ile kontrol ([WWDC25](https://developer.apple.com/videos/play/wwdc2025/277/)) | Ücretsiz, yerleşik, hızlı iddiası; Türkçe doğrulanmalı |

**Hız:** Bulabildiğim tek karşılaştırma: Android'de sherpa-onnx ile whisper.cpp arasında aynı model için **51 kata kadar fark** (üçüncü taraf blog, tablolar bozuk okundu; [VoicePing](https://voiceping-landingpage-prod.pages.dev/en/blog/research-offline-speech-transcription-benchmark/) erişilemedi, arama özetine dayanıyor). Dimensity 9000 üzerinde FUTO (whisper.cpp) kullanıcı notu: tiny hızlı ama yetersiz doğruluk, base en iyi denge, small "standart kullanım için yeterince hızlı değil" ([gist](https://gist.github.com/danielrosehill/8de84be9e906b5a2d3b94e554e8961af)). **Kendi tahminim [DOĞRULANMADI]:** orta seviye telefon CPU'sunda whisper.cpp base q5 gerçek zamanın ~2–4 katı hızlı, small ~0,5–1×. Yani **10 dk video: base ≈ 3–5 dk, small ≈ 10–20 dk**. Bellek: base ~150–300 MB, small ~500–900 MB sınıfı **[tahmin]**. Qualcomm NPU yolu (AI Hub, quantize Whisper-small) var ama her SoC'ye taşınmaz.

**Türkçe WER:** Resmî sıfır-atış tablosu bulamadım. Sinyaller: large-v3 sıfır-atış CER FLEURS 2,42, Common Voice 25 5,15 (CER, WER değil; [BuzzASR](https://huggingface.co/BuzzASR/turkish)); küçük model sıfır-atış WER ~%23,7 (Common Voice 9, whisper-small) ve ince ayarlı base ~%30 (CV16) (HF kartları). Çıkarım: **Türkçede small-altı modeller dolgu/zaman hizalaması için zayıf; WER %25–40 beklenmeli [DOĞRULANMADI, karışık kaynaklar]**. Türkçe için ince ayarlı Whisper-small/turbo kontrolleri (örn. [selimc/whisper-large-v3-turbo-turkish](https://huggingface.co/selimc/whisper-large-v3-turbo-turkish)) var ama lisans ve boyut kontrolü gerekir.

**MVP önerisi:** Whisper base/small q5 (whisper.cpp) + isteğe bağlı bulut (Türkçe için "yüksek kalite" seçeneği, Whisper large-v3-turbo sunucuda, reklamla karşılanamıyorsa ödüllü reklam karşılığı). İngilizcede Moonshine denenebilir (hız).

---

## 4. Podcast → Shorts

**Öne çıkan an bulma:**
- *Sezgisel (cihazda, ücretsiz):* konuşma hızı artışı, ses enerjisi/perde değişimi, kahkaha/alkış, soru-cevap sınırları, anahtar kelime listesi ("şaşırtıcı", "hiç kimse", "sır"), cümle bütünlüğü (klip cümle sınırında başlayıp bitmeli).
- *LLM:* Transkripti büyük pencerelerle verip "fikir bütünlüğü" olan 20–60 sn aralığı seçtirmek, segment başına 1–100 puan vermekten daha iyi sonuç veriyor (açık kaynak shorts üreticilerinin tecrübesi; [örnek](https://www.mintlify.com/SamurAIGPT/AI-Youtube-Shorts-Generator/introduction)). Akademik: [Rhapsody](https://arxiv.org/html/2505.19429v1) (podcast öne çıkan veri seti), [Spotify LLM önizleme](https://arxiv.org/html/2505.23908v1). 
- **Maliyet:** 1 saatlik podcast ≈ 9–10 bin kelime ≈ 13–15 bin token **[tahmin]**; küçük bulut model (ör. GPT-4o-mini sınıfı, Gemini Flash-Lite sınıfı) için güncel fiyatla kullanıcı başına bir çağrı **1 kuruş altı–birkaç kuruş** düzeyinde olmalı **[fiyatı doğrulamadım]**. Cihazda LLM: LiteRT-LM Gemma 3n E2B S24 Ultra CPU'da prefill 111, decode 16 token/sn ([Google](https://developers.google.com/edge/litert-lm/overview)); orta seviye telefonda 2–5 token/sn anekdotu ([dev.to](https://dev.to/samdude/gemma-4-on-android-tricks-for-faster-on-device-inference-3kj5)). 15 bin token'lık transkripti orta telefonda prefill etmek dakikalar sürer → **cihazda LLM MVP için gerçekçi değil**, bulut + önce sezgisel ön eleme (tüm transkript yerine ilk 10 aday pencere gönder → maliyet 5–10× düşer).

**Dikey kırpma:** MediaPipe Face Detection (BlazeFace) cihazda gerçek zamanlı; Android'de ölçülmüş gecikme bulamadım **[DOĞRULANMADI]**. Yüz kutusunu 2–4 kare/sn örnekle, ortala, **kutu merkezini Kalman/üstel yumuşatma** ile takip et, ölü bölge (kamera yalnız yüz kutu dışına çıkınca kaysın) ile titremeyi önle. **Aktif konuşmacı:** LR-ASD (0,84M param, 0,51 GFLOPs, ~%94,5 mAP; [GitHub](https://github.com/airmeet/LR-ASD), [CVPR 2023 Light-ASD](https://arxiv.org/abs/2303.04439)); ONNX sürümü "mobil gerçek zamanlı" diye geçiyor ([deeptalk-asd](https://pypi.org/project/deeptalk-asd/)) ama doğrulanmadı. MVP'de basit kural: iki yüz varsa ses seviyesi/dudak hareketi (landmark ağız açıklığı varyansı) ile konuşanı seç; LR-ASD v2'ye bırak.

---

## 5. Otomatik müziğe senkron edit

Eldeki vuruş takibi büyük avantaj. Hat:
1. **Sahne kesmeleri:** histogram/kare farkı (kural tabanlı, PySceneDetect mantığı).
2. **Anlık puanlama (kural):** bulanıklık (Laplacian varyansı), parlaklık, yüz var mı (BlazeFace), kamera hareketi (optik akış büyüklüğü; hafif: seyrek Lucas-Kanade), kaydırma/sallanma cezası.
3. **Yerleştirme (kural):** vuruşlara göre klip uzunluğu (1/2/4/8 vuruş), müzik enerjisine göre (nakarat/drop → hızlı, kısa kesim; nakaratı yakalamak için enerji+spektral akı bölütleme). Aynı klibi tekrar etmeme, kronolojik/rastgele (tohumlu) seçenek.
4. **Efekt kuralları:** drop'ta flaş + zoom darbesi, vuruşta küçük "punch" zoom, geçişte whip/glitch; efekt yoğunluğu enerjiyle orantılı. Senin mevcut "vuruşa efekt yerleştirme"in zaten bunu yapıyor.
5. **Şablonlar:** CapCut tarzı = vuruş-zaman çizelgesi + yer tutucu klip yuvaları + efekt listesi (JSON). **ML gerektiren tek yer:** "estetik/ilgi çekicilik" puanı (isteğe bağlı küçük görüntü modeli) — ilk sürümde gerek yok.

→ **Kural tabanlı %90, ML %10.** Zorluk: orta (UX ve test, algoritma değil).

---

## 6. Hareketli altyazı (kelime vurgulu)

Gerekli: her kelime için başlangıç/bitiş ms. **Doğruluk gereksinimi:** göz kelime vurgusunda ~±80–100 ms'ye kadar fark etmez; ±150 ms'den fazlası "geç" görünür **[gözlem, kaynaklı değil]**. Whisper/whisper.cpp DTW genelde bu aralığa yakın ama sessizliklerde ve dolgularda kayar; CrisperWhisper ~30–41 ms (lisans!). **Öneri:** ASR metni + (varsa) **MMS/wav2vec2 zorlamalı hizalama** ikinci geçiş (sunucuda) ya da cihazda ONNX'e çevrilmiş hizalayıcı; ASR kelimelerini 25–50 ms kayma toleransı ile "yumuşat" (sınırları VAD ile snap). SRT içe aktarmada satır zamanı var, kelime zamanı yok → satır içinde karakter sayısıyla orantılı dağıtım (kaba ama çoğu zaman yeterli).

---

## 7. Net öneri (MVP)

| Özellik | Hat | Zorluk |
|---|---|---|
| Sessizlik kesme | Cihaz: Silero VAD + enerji eşiği + pay + çapraz geçiş | Kolay |
| Kelime zaman damgalı transkript / altyazı | Cihaz: whisper.cpp base q5 (İng.), small q5 (Türkçe, yavaş) + isteğe bağlı bulut large-v3-turbo; VAD ile parçalama | Orta |
| Hareketli altyazı | Cihaz: transkript kelimeleri + VAD snap; gelişmiş: sunucuda MMS hizalama | Kolay–Orta |
| Dolgu kesme (İng.) | Whisper + verbatim istem + akustik doğrulama (kural) → kendi küçük CNN'in | Orta |
| Dolgu kesme (Tr.) | Sözcük listesi (şey/yani, ASR'den) + "ııı/eee" için ünlü-duraklama kuralı; kendi verinle CNN (2. aşama) | Zor |
| Shorts öne çıkan an | Cihaz: sezgisel puan; bulut: küçük LLM ile ilk N aday (opsiyonel) | Orta |
| Dikey kırpma | Cihaz: BlazeFace + yumuşatılmış takip; aktif konuşmacı v2 (LR-ASD) | Orta |
| Müziğe senkron otomatik edit | Cihaz: kural tabanlı (sahne+hareket+vuruş+şablon) | Orta |

**Test seti:**
- *Dolgu:* 20 klip (İng. 10 + Tr. 10; her biri 1–3 dk; kayıt koşulları çeşitli: telefon, kulaklık, gürültü). Elle işaretle: dolgu başlangıç/bitiş (Audacity etiketi → CSV). Metrik: ±100 ms toleransla kesinlik/geri çağırma/F1; "yanlış kesilen anlamlı kelime sayısı" ayrıca.
- *Sessizlik:* aynı klipler; hedef = elle "doğru" kesim listesi; metrik: konuşma kaybı (ms) ve kalan sessizlik süresi.
- *Hizalama:* 50–100 kelimelik altın etiketli parça (Praat/MFA ile elle düzelt); metrik: kelime başlangıç hata medyanı ve %90'ıncı yüzdelik.
- *ASR:* WER/CER (ASR normalleştirme: küçük harf, noktalama yok; Türkçede `ToLowerInvariant` tuzağı).
- *Sentetik:* temiz konuşmaya bilinen yerlere önceden kaydedilmiş dolgu ("ııı", "um") ekleyerek ve gürültü/oda yankısı karıştırarak zemin gerçeği otomatik üret; sentetik sonuçlar gerçekle karşılaştırılıp **güvenilmez diye işaretlenmeli**.
- Sahne/otomatik edit: öznel puan (5 kişi, çift körleme A/B).

---

## En büyük riskler
1. **Türkçe dolgu/ASR kalitesi:** küçük modellerde WER yüksek, dolgu tanıma için hazır model/veri yok; ürün vaadi İngilizce'den zayıf kalır.
2. **Lisans:** CrisperWhisper ve PodcastFillers ticari kullanıma kapalı; reklamlı uygulama için kullanılamaz.
3. **Telefon performansı/ısı/bellek:** small+Türkçe çok yavaş; Android çeşitliliği (SoC, OEM'in SpeechRecognizer'ı kaldırması).

## Doğrulanamayanlar
whisper.cpp telefon RTF rakamları (tahmin); Android BlazeFace gecikmesi; whisper.cpp DTW ms hatası; Türkçe sıfır-atış WER tablosu; Silero lisans/boyut; LLM güncel fiyat; pay/çapraz geçiş değerleri (öneri); Türkçe dolgu için veri ihtiyacı (tahmin).
