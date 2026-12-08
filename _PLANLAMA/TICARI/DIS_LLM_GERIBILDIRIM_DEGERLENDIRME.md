# Dış LLM'in editör geri bildirimi — BM değerlendirmesi (2026-12-08)

> Kaynak: `C:\Herself\_PLANLAMA\EDITOR_GERIBILDIRIM.md`. Başka bir LLM, 17 TikTok edit'ini ölçüp vfxcli ile edit2–4'ü yaparken yazdı.
> Hata bildirimi kuralıyla kontrol edildi: her madde kodda ya da vfxcli çıktısında doğrulandı.

| # | Madde | BM bulgusu | Nerede / plan |
|---|---|---|---|
| 1 | 2.5B kamera / parallax yok | **Doğru.** `setCamera` yalnız x, y, zoom, rotationDeg, shake alıyor; izlerde derinlik yok, tüm tuval aynı oranda büyüyor | Yeni madde. Edit kitlesinin "3B hissi" bu → ticari öncelik yüksek. Önerisi (iz/klip başına Z + kamera z/fov, ölçek = d/(d−z)) motora uygun |
| 2 | Konu ayırma (arka plan silme) yok | **Doğru.** Yalnız renk anahtarı (colorkey) var, ML ile ayırma yok | Ticari vizyonda v2 adayıydı. **Lisans dikkat:** BiRefNet'in lisansı doğrulanmalı; RMBG 1.4/2.0 ticari kullanıma kapalı (doğrulanacak) |
| 3 | Derinlikli parçacık / bokeh küreleri yok | **Doğru.** `sparks` noktadan saçılma, `sc_bokeh` bulanıklaştırma; süzülen parçacık üreticisi yok | Üretici katmana yeni üretici: orta zorluk. 1 ile birleşirse güçlü |
| 4 | Anamorfik çizgi, ışık süpürmesi, kenar ışığı yok; glow beyaz yüzde patlıyor | **Doğru.** `glow`'da eşik (0,7) var ama "yalnız küçük kaynaklar" (boyut süzgeci) yok; streak/lightsweep/rimlight yok | Yeni efekt + geçiş adayları; lightsweep geçişi edit kitlesi için çok kullanışlı |
| 5 | 4 font, hepsi sans; harf harf animasyon yok | **Doğru.** `text-styles` → Inter, NotoSans, Anton, BebasNeue | D12'de yeni yazı tipleri (OFL), D11'de harf/kelime kaydırmalı animasyon (C49) zaten planlı. Serif + sinematik font eklenmeli. Kullanıcı fontu yükleme: dağıtılan sürümde font lisansına dikkat |
| 6 | Alfa video / PNG dizisi içe aktarma yok | **Doğru, biliniyordu** (MediaImporter yuv420p'ye çevirip alfayı atıyor) | D11, C67 |
| 7 | Efekt başlangıcı ilk videonun süresiyle sınırlı | **GERÇEK HATA.** `EffectCommands.cs:749` `CheckInsideMedia`, zaman çizgisinin sonuna değil `Doc.Media`'nın (ilk/ana medya) süresine bakıyor. Üretici ya da görsel klipler videodan uzunsa sonrasına efekt konamıyor | **D9-2 parti 2**'ye: sınır = proje (zaman çizgisi) süresi. Küçük iş |
| 8 | "Vurguya kurgu" (klip kesme) yok | **Kısmen.** `alignToBeats` var ama yalnız mevcut öğelerin başını en yakın vuruşa ≤ 150 ms kaydırıyor; klasör + müzik → kesilmiş klip dizisi yok | **Ticari ürünün çekirdeği** ("otomatik mod"). Yeni niyet komutu `cutToBeats`: en kısa/en uzun plan süresi, bölüme göre yoğunluk, güçlü vurguda giriş animasyonu |
| 9 | LUT / eğriler yok | **Doğru.** Katalogda `lut` ya da `curves` yok | LUT (.cube) D12'de (C40). Eğriler (curves) yeni |
| 10 | Ses efekti kitaplığı yok | **Doğru** | Ticari vizyon §6b-4 (kodla üretilen SFX + "kesmelere whoosh koy") |

**Korunacaklar** (LLM'in övdükleri): JSON komut yapısı ve hata mesajları (en yakın boş yer, aralık uyarıları), her sayı alanında `setKeyframe`, `setModulator`, `contact-sheet`, `lint`, `loudness`, `--limiter`, zarf modeli.
Bunlar "yapay zekâyla edit" kozunun gerçek bir testten geçtiğini gösteriyor.

**Asıl çıkarım:** LLM bu maddeler için editörün dışında Python araçları yazmak zorunda kaldı (katman3d, ayir, yazi, build_editN). Hepsi editörün içinde olsa, ürünün otomatik modu bu kalitede edit'i tek komutla yapabilir.
Ticari önceliğe göre sıra:
1. 8 (cutToBeats) + 10 (SFX): otomatik modun çekirdeği.
2. 7: küçük hata düzeltmesi.
3. 3 + 4 (parçacık, ışık süpürmesi, streak).
4. 1 (2.5B kamera).
5. 2 (konu ayırma, lisans kontrolüyle).
6. 5 / 6 / 9 zaten planlı dalgalarda.
