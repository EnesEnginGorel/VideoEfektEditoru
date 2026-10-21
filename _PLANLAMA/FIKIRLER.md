# FİKİRLER

> Ürün fikirleri havuzu. Buradaki bir fikir **karar değildir**; karar olunca BASMUHENDIS.md'ye, iş olunca
> YOL_HARITASI.md'ye taşınır. Her fikrin bir numarası, durumu ve hangi faza aday olduğu yazılır.
>
> Durumlar: 💡 fikir · 🔍 araştırılacak · 📌 planlandı · ✅ yapıldı · ❌ vazgeçildi

---

## F-001 · Matematiksel efekt motoru 📌 Faz 1
Video kare kare okunur, her kareye shader (SkSL) efektleri uygulanır. Efekt = "piksel fonksiyonu":
`renk = f(koordinat, zaman, parametreler)`. Çekirdek fikir; bkz. BASMUHENDIS §5.1.

**İlk efektler ve matematiği (görsel karşılığıyla):**

| Efekt | Formül özü | Gözle ne olur |
|---|---|---|
| Shake | `p += A·sin(2πft)·e^(−kt)` (x ve y için farklı frekans) | Görüntü titrer, yay gibi söner |
| Flash | `c = mix(c, beyaz, e^(−kt))` | Anlık beyaz patlama, hızla kaybolur |
| RGB kayma | `r = img(p+d).r, b = img(p−d).b` | Kırmızı/mavi kenarlar ayrışır, "lens/darbe" hissi |
| Zoom punch | `p = merkez + (p−merkez)/(1+s·zarf)` | Görüntü bir an içeri "zıplar" |
| Vinyet | `c *= 1 − |uv−0.5|²·güç` | Kenarlar kararır, göz merkeze gider |
| Glow | parlak pikselleri ayır → bulanıklaştır → ekle | Işıklar etrafa taşar |
| Glitch | `hash(floor(y·satır) + floor(t·hız))` ile şerit kaydır + kanal ayır | Dijital bozulma blokları |

Ortak desen: **dalga × zarf**. Zarf (`e^(−kt)`, `smoothstep`, `1−t`) efektin "ne zaman, ne kadar"ını; dalga
(`sin`, gürültü, hash) "nasıl"ını belirler. Bu desen ses efektlerinde aynen tekrar eder (F-006).

## F-002 · Preset ve Paket (efekt + zamanlama kaydetme) 📌 Faz 1
- **Preset:** bir efektin ayarlanmış hali (ör. "Sert Shake": genlik 40, frekans 18, süre 400 ms).
- **Paket:** birden çok preset + her birinin zaman kayması. Ör. "Darbe" = Shake@0ms + Flash@0ms + Shake@250ms.
- Paket zaman çizgisinde istenen saniyeye bırakılır; aynı paket her videoda tekrar kullanılır.
- Kullanıcının **kendi efekt sistemi** gibi: bir kez tasarla, her yerde kullan.

## F-003 · Kullanıcının kendi efektini yazması (SkSL/GLSL editörü) 📌 Faz 2
- Metin kutusu + "Derle" düğmesi + hata satırı gösterimi + canlı önizleme.
- Parametre şemasını (JSON) da kullanıcı yazar → kaydırıcılar otomatik oluşur.
- Çok kullanılmayacak (asıl kaynak hazır kütüphane), ama mimari (K-005) sayesinde ucuz.
- İleri adım: GLSL (ShaderToy / ISF tarzı) yapıştırınca SkSL'e **otomatik dönüştürme** (`vec2→float2`,
  `texture(iChannel0, uv)→image.eval(uv*uResolution)`, `iTime→uTime`, `fragColor` dönüşü…). Yarı otomatik yeter.

## F-004 · Efekti "pişirip" varlık olarak saklama (yeşil ekran / obje) 💡 Faz 3
Öğrencinin fikri: shake, flash, glitch gibi efektleri **bir yeşil ekrana ya da bir objeye** uygulayıp
**resim/video olarak kaydetmek**, sonra başka projelerde rahatça kullanmak.

**Başmühendis notu — önemli ayrım:** Efektler iki türdür.
1. **Bozan (distortion/transform) efektler:** shake, zoom punch, RGB kayma, dalga. Bunlar **alttaki görüntüyü**
   değiştirir. Boş bir yeşil ekrana shake uygularsan yeşil ekran titrer — görünür hiçbir şey kalmaz.
   → Bunlar **tarif** olarak saklanır (preset/paket: parametre + zamanlama). Zaten F-002 bu.
2. **Ekleyen (overlay/generatör) efektler:** flash, ışık patlaması, glow parlaması, parçacık, glitch blokları,
   yazı, şekil. Bunlar kendi pikselini **üretir**.
   → Bunlar **pişirilmiş varlık** olarak saklanabilir: alfa kanallı video (PNG dizisi, WebM VP9 alfa veya
   MOV ProRes 4444/QTRLE) ya da yeşil zeminli video. Sonra üst katman olarak bindirilir.
3. **Objeye uygulama:** bir obje (PNG, alfalı) + efekt → pişir → alfalı klip. Bu, ikisinin karışımıdır ve
   en güçlü kullanım: "zıplayan, parlayan logo" gibi hazır animasyonlu varlıklar.

Gerekenler: katman (layer) sistemi, alfa ile dışa aktarma, chroma key efekti (yeşili alfaya çevirme — bu da
sadece bir shader: `alfa = smoothstep(eşik, eşik+yumuşaklık, uzaklık(renk, yeşil))`). → Faz 3.

**Güncelleme (VFX Factory'den gelen ders, K-011):** Işık türü öğeler (flaş, glow, şok halkası, kıvılcım) için
**alfa hiç gerekmiyor**: siyah zeminde render et, editörde `add`/`screen` ile bindir. Siyah + toplama = etkisiz,
ışık = parlatma. Alfa yakalama kırılgan (kademelere düşüyor). Böylece F-004'ün ışık kısmı **Faz 2'ye** çekilebilir,
çünkü katman sistemi gerekmez, yalnızca "overlay video + karışım modu" yeter. Alfa yalnız opak obje/yazı için (Faz 3).

## F-005 · Hazır efekt kütüphanesi 🔍 Faz 2
- Asıl kullanım bu: kullanıcı yazmaz, seçer.
- Kaynak adayları: gl-transitions, ISF kütüphanesi, öğrencinin yan projesi (efekt üretici), kendi yazdıklarımız.
  Lisans kontrolü şart → ARASTIRMA.md §2.
- Kategoriler: Darbe (shake/flash/zoom), Renk (grade, ton, kontrast), Bozulma (glitch, VHS, dalga),
  Işık (glow, lens flare, ışık sızıntısı), Geçiş (iki kare arasında — Faz 3, iki kaynak gerektirir), Stilize (piksel, posterize, ASCII).

## F-006 · Matematikle ses efektleri (SFX) 💡 Faz 4
- NAudio (MIT) ile. Sentez: osilatör (sin, kare, testere) + gürültü + zarf (ADSR) + filtre.
  - "Vuruş" (kick/impact): `sin(2π·f(t)·t)·e^(−kt)`, `f(t)` hızla düşer (pitch sweep) → "bum"
  - "Whoosh": beyaz gürültü → band geçiren filtre, merkez frekansı zamanla kayar, zarf yavaş açılıp kapanır
  - "Glitch sesi": kısa kare dalga parçaları + rastgele kesilme
- Paket = görüntü + ses birlikte (Darbe paketinde shake ile "bum" aynı anda).
- Görüntü efektleriyle **aynı model**: ses efekti = kod + parametre şeması + süre. Aynı preset/paket tabloları
  `MediaType` (Video/Audio) sütunuyla genişletilebilir.

## F-007 · Düğüm (node) tabanlı efekt düzenleyici 💡 Faz 5+
- Fusion/Nuke/Blender gibi: kutular ve kablolar; her kutu bir efekt, kablo = görüntü akışı.
- Bizim modelde zaten zincir var (efekt1 → efekt2). Düğüm editörü = zinciri **graf** yapmak (dallanma, karıştırma).
- Ödev için gereksiz; öğrenme ve "vay" etkisi için harika. Ancak çekirdek sağlam olduktan sonra.

## F-008 · Paket paylaşımı (dışa/içe aktarma) 💡 Faz 2
- Paketi tek bir `.pkt.json` dosyası olarak dışa aktar (efekt kodları + presetler + zamanlama).
- Başka kullanıcı içe aktarır → kendi kütüphanesine kopyalanır. CRUD'a doğal ek, hocaya gösterilecek güzel bir özellik.

## F-009 · Önizlemede "efekt anını" görme 💡 Faz 1 bonus
- Zaman kaydırıcısı üzerinde paket işaretleri (renkli şeritler). Tıklayınca o pakete atla.
- Preset düzenlerken önizleme otomatik olarak efektin başına sarar ve döngüde oynatır.

## F-011 · Preset listesinde hareketli önizleme kartları 💡 Faz 1 bonus (G08)
Her presetin yanında küçük (ör. 160×90) döngüsel önizleme: sabit bir örnek kare + efekt, ~1 sn döngü.
CRUD ekranını sunumda çok daha etkileyici yapar. (VFX Factory başmühendisinin önerisi.)

## F-012 · VFX Factory köprüsü 💡 Faz 2–3 (K-012)
Kardeş proje VFX Factory'den alınabilecekler:
1. **Hazır ışık öğeleri** (darbe flaşı, şok halkası) → siyah zeminde kare kare render → editörde overlay (add/screen).
2. **Şekil matematiği:** VFX Factory `engine/blocks/shapes.glsl` içindeki SDF şekiller (daire, halka, yıldız, kapsül)
   ve gürültü fonksiyonları → SkSL'e çeviri (`vec2→float2`). "Kendi pikselini üreten" efektlerin temeli.
3. **Doku fabrikası:** Python ile üretilmiş gri dokular (flaş yıldızı, halka, kıvılcım) ve renk rampaları → efekt dokusu.
4. **Ortak paket şeması:** paket = öğe + zaman kayması + şiddet (parlaklık) oranı + ölçek oranı. İki proje aynı
   JSON'u kullanırsa paketler iki yönlü taşınır (F-008 ile birleşir). Bizde `PackItems.Intensity` bunun için var.
5. **Yön:** Editör, VFX Factory öğeleri için **gerçek video üzerinde deneme tezgâhı** olur.
Kural: yalnız öğrencinin kendi ürettiği materyal girer (K-012).

## F-013 · Overlay paketi satmak (ticari fikir) 💡 ayrı proje
VFX Factory öğelerini "video overlay paketi" (siyah zeminde vuruş flaşları, halkalar, kıvılcımlar, mp4/mov) olarak
CapCut/Premiere kullanıcılarına satmak; Unity Asset Store'dan daha kolay bir pazar olabilir. Okul projesinin
kapsamı değil; aklında olsun.

## F-014 · Yapay zekâ ile kullanım ve düzenleme 📌 taban şimdi (K-016), özellik M3+
Hedef: bir LLM (Claude vb.) editörü bir insan gibi kullanabilsin.
- **Uygulama içi asistan:** "Bu videoya 3. saniyede sert bir darbe koy, flaş biraz sıcak olsun" → komutlara çevrilir
  (`PlacePack`, `SetParam`), önizlemede görünür, kullanıcı onaylar.
- **Efekt yazdırma:** "Su altı efekti yap" → LLM SkSL + şema yazar → derlenir; hata olursa hata metni LLM'e geri verilir, düzeltir.
  Skia shader'ı dosya/ağa erişemez → güvenli.
- **Dış erişim:** `vfxcli` (artık M1, K-020), proje dosyasının canlı yeniden yüklenmesi (M2) ve MCP sunucusu (M2 sonu/M3;
  C# SDK net48'de çalışıyor) → Claude Code gibi ajanlar projeyi doğrudan düzenler, PNG ile kontrol eder.
- **Efekt yazdırma belgesi:** `docs/EFEKT_YAZMA.md` (K-022) — LLM'e verilecek tek belge; asistanın sistem promptu da bu.
- **Neden şimdiden taban:** komut katmanı ve JSON proje biçimi sonradan eklenirse tüm formların yeniden yazılması gerekir.

## F-015 · Rounds olay listesinden otomatik kurgu 💡 S (ayrı tut)
Öğrencinin Rounds simülasyonu vuruş/öldürme/dalga başlangıcını zaman damgalı olay olarak üretiyor. Editör "olay listesi içe aktar"
(JSON: `[{ "t": 3.21, "type": "kill" }, …]`) desteklerse: her öldürmeye "Darbe" paketi, her dalga başına sinema bandı + zoom punch
otomatik yerleşir. K-016 komut katmanı sayesinde bu sadece `PlacePack` komutlarının listesi. M1'den sonra.

## F-016 · Paylaşılan preset galerisi 💡 M2
Herkese açık/özel preset ve paketler, arama, beğeni, "kopyala ve düzenle". Tablolarda `IsPublic` şimdiden var (K-017).
Hocaya: daha zengin CRUD + yetki (kim neyi görebilir/silebilir) + işlem kaydı.

## F-010 · İsim önerileri 💡
Shake'n'Bake · MathFX · Darbe · FormulFX · Kare Kare · SinüsFX · Zarf · Kıvılcım

---

## "CapCut / Alight Motion / node sistemlerinde neden böyle bir şey yok?" (2026-10-21 tartışması)

Kısmen **var**, ama bizim birleştirdiğimiz şekilde yaygın değil:
- **After Effects:** "Animation Presets" (`.ffx`) — efekt + keyframe'leri kaydedip başka katmana uygulama. Fikrimizin profesyonel karşılığı.
- **DaVinci Resolve / Fusion:** "Macro" ve Fusion şablonları — düğüm gruplarını kaydedip tekrar kullanma.
- **Final Cut + Apple Motion:** Motion'da yapılan efekt şablon olarak Final Cut'a yayınlanır.
- **Alight Motion / CapCut:** hazır efekt ve şablonlar var; Alight Motion'da efekt/eleman ön ayarı ve proje paylaşımı var.
  Ama kullanıcı **kendi shader'ını yazıp** zamanlamalı paket hâline getiremez.

**Neden mobil/kolay editörlerde kullanıcı shader'ı yok?**
1. **Uyumluluk:** Kullanıcı shader'ı binlerce farklı telefon GPU'sunda çökebilir/yanlış görünebilir; destek maliyeti büyük.
2. **İş modeli:** Şablon ve efekt satmak (veya üyelikle sunmak) gelir kaynağı; kullanıcının kendi yapması bunu azaltır.
3. **Hedef kitle:** Çoğu kullanıcı formül yazmak istemez; "tek dokunuş" ister.
4. **Güvenlik/performans:** Sonsuz döngülü bir shader cihazı kilitleyebilir; sunucuda paylaşım moderasyon ister.

**Bizim farkımız:** Masaüstü + tek kullanıcı + öğrenme odaklı + "efektin matematiği açık". Profesyonel araçların
preset/macro fikrini, ShaderToy'un "formül yaz, gör" fikriyle birleştiriyoruz. Sunumda bu cümle iyi durur.
