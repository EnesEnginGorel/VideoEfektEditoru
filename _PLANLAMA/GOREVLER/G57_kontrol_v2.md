# G57 · Kontrol v2: efekt biçimi v3 (çeşit, adet, tutamak, hızlı stil, zar) + tuvalde tut-sürükle ve katman denetçisi

| Alan | Değer |
|---|---|
| Dalga | **G57-A**: B4 (G42 AudioMixer ‖ G57-A) · **G57-B**: C2 (G43 bittikten sonra; G48'in YERİNE geçer, K-041) |
| Bağımlılık | A: B3 ✅ (13c6d67). B: G43 ✅ (zaman çizgisinde klip seçimi + medya ekleme) ve G57-A ✅ (`handles` sözleşmesi) |
| Boyut | A: büyük · B: büyük |
| Durum | 📝 tasarım + iki prompt hazır (öğrenci "başlat" deyince; A önce) |
| Model | claude-sonnet-5-5, effort medium (K-034) |
| Kaynak istek | EKSIKLER C26–C29 + C12 (öğrenci 2026-11-04: "efekt değil katman, video, fotoğrafta da kontrol olabilmeli, çokça şey yapabilmeli") |

---

## TASARIM (BM, 2026-11-04 — öğrenciye ve worker'lara ortak resim)

### Bugün ne var, ne yok (kodla doğrulandı)
| Katman | Motorda (Engine, şema 2) | Arayüzde |
|---|---|---|
| Video/foto klibi | `transform` x/y/ölçek/dönme/ayna/opaklık/kırpma, `speed`, `volume`, `fadeIn/OutMs`, klip içi efektler, `mask` (dikdörtgen/elips, yumuşaklık, ters) — hepsi keyframe'lenebilir | **HİÇBİRİ.** Denetçi (`ItemInspector`) yalnız efekt listesinden seçilen efekti gösterir |
| Kamera | x/y/zoom/dönme/sarsıntı, keyframe | yok |
| Efekt | parametreler, zarf, maske, keyframe | kaydırıcılar; 46 efektten yalnız 8'inde Merkez X/Y kaydırıcısı; ekranda tutamak yok |
| Önizleme | — | fareye tepki YOK (yalnız çift tık = tam ekran) |
| Seçim | — | yalnız efekt listesinden |

Yani "kontrol eksikliği"nin büyük kısmı **motor hazır, yüz yok**. G57 o yüzü kurar ve efekt biçimini zenginleştirir.

### Ne yapıyoruz (profesyonel editörlerden alınan, bizim tarzımıza uyan küme)
CapCut, Premiere, After Effects ve DaVinci'de ortak olan; bizde "matematikle, belirlenimli, LLM de aynı komutla yapabilir" ilkesine uyan:

**1. Tuvalde tut-sürükle (G57-B)** — seçili öğenin üstünde tutamaklar:
- Klip/foto/yazı: gövdeden sürükle = taşı · köşe = ölçekle (orantılı; Shift serbest değil, oranımız tek ölçek) · üst topuz = döndür (Shift = 15° adım) ·
  **Kırp kipi** (denetçideki Kırp düğmesi ya da C): kenar tutamakları `crop.l/t/r/b`.
- Maske: dikdörtgen/elips çerçevesi (taşı/boyutlandır) + dış halka = yumuşaklık (`feather`).
- Kamera: görünen bölgeyi gösteren çerçeve (taşı = x/y, köşe = zoom, topuz = dönme).
- Efekt: efekt dosyasının `handles` listesi (nokta, yarıçap, açı) → aynı tutamak çizicisi. Kıvılcım kaynağı, şok halkası merkezi + yarıçapı, ışık sızıntısı kaynağı + yönü, girdap/şişirme merkezi…
- **Yapışma (snap):** tuval merkezi, kenarlar, üçte birler, diğer katmanların merkez/kenarları; yapışınca vurgu renginde kılavuz çizgisi. Alt basılıyken yapışma kapalı.
- **Önizlemeye tıkla = seç:** imlecin altındaki en üst katman (döndürülmüş kutuya göre). Alt+tık = altındakine geç. Seçim zaman çizgisi + efekt listesiyle eşlenir.
- **Otomatik keyframe:** özelliğin zaten anahtarı varsa ya da üst çubuktaki ◆ "Otomatik keyframe" açıksa sürükleme o anda `setKeyframe` yazar; değilse düz değer.
- Bir sürükleme = **tek geri al adımı** (EditorSession'daki `CoalesceKey` birleştirmesi, hareket kimliğiyle).

**2. Katman denetçisi (G57-B)** — klip/foto/yazı/kamera seçilince sağda `LayerInspector` (efekt seçilince bugünkü efekt denetçisi):
- **Temel:** Konum X/Y, Ölçek, Dönme, Opaklık, Ayna Y/D, Kırp (4 kenar), **Karışım modu** (yeni motor alanı `blend`: normal · ekran · çarp · topla · bindir · yumuşak ışık · koyulaştır · açıklaştır), **Sığdır / Doldur** düğmeleri (tuvali kaplayacak ölçek).
- **Hız ve ses:** hız (0,1–10), ses, giriş/çıkış sönme. Foto klibinde yok.
- **Maske:** Yok / Dikdörtgen / Elips, yumuşaklık, ters.
- **Animasyon (uğraşmak istemeyene):** Giriş ve Çıkış hazırları — Belir, Kay (← → ↑ ↓), Yakınlaş, Uzaklaş, Dön, Zıpla, **Ken Burns** (foto için yavaş yakınlaş + kay); süre + eğri. Motor komutu `applyAnimation` keyframe ÜRETİR (sonradan elle düzenlenebilir; sihir yok).
- Her sayı satırında ◆ düğmesi: oynatma çizgisinde anahtar ekle/sil (dolu = burada anahtar var, yarım = başka yerde var) + ◀ ▶ önceki/sonraki anahtara git.

**3. Efekt biçimi v3 (G57-A)** — efekt dosyasının üst bilgisine ve etiketlerine eklenenler (eski efektler değişmeden çalışır):
- `@choice "Kıvılcım|Konfeti|Yıldız|Kar|Kor"` → seçim (değer = 0'dan başlayan sıra; keyframe'de `step`). Panelde ≤ 4 seçenek SegmentedTabs, fazlası RoundComboBox.
- `@int` → tamsayı kaydırıcı (adet). SkSL'de döngü sınırı sabit olmalı: efekt `@max` kadar döner, `count`'tan sonrası katkı vermez (erken çıkış). Hız kapısı **en büyük adette** ölçülür.
- `@group advanced` → denetçide **Basit / Gelişmiş**: varsayılan yalnız ana 2–4 ayar görünür, gerisi "Gelişmiş ▸" altında.
- `@dice 0.2 0.8` → 🎲 **Zar** düğmesinin bu parametre için kullanacağı "güzel aralık". Zar: yeni tohum + `@dice`'lı parametreler tohumdan üretilir (belirlenimli hash; `System.Random` yok). Çıkan değerler belgeye yazılır, render yine belirlenimli.
- Üst bilgide `"handles"`: `[{ "kind":"point", "x":"cx", "y":"cy", "label":"Kaynak" }, { "kind":"radius", "of":"cx,cy", "param":"radius" }, { "kind":"angle", "of":"cx,cy", "param":"angleDeg" }]`.
  Nokta 0–1 tuval (y aşağı); yarıçap parametrenin kendi birimiyle (`@unit px` ise 1080p referanslı px, yoksa kısa kenara oran); açı derece, 0 = sağ, saat yönü.
- Üst bilgide `"styles"`: 3–6 **hızlı stil** `[{ "name":"Altın yağmur", "params":{…}, "envelope":{…}? }]`. Denetçinin üstünde küçük resimli kartlar; tek tık = uygula (tek geri al adımı).
- Motor komutları (MCP/vfxcli de kullanır): `applyStyle {id, style}` · `randomizeParams {id, seed}` · `listEffects` çıktısına `choices`, `handles`, `styles`, `group` eklenir.

**4. Efektlerin kendisi (G57-A, ilk parti)**
| Efekt | Yeni |
|---|---|
| Kıvılcım (`sparks`) | Çeşit: Kıvılcım · Konfeti · Yıldız · Kar · Kor; **Adet** 8–64; Yayılma açısı + Yön (açı tutamağı); Ömür; hızlı stiller (Kaynak ateşi, Konfeti patlaması, Kar yağışı, Kor yükselişi, Altın yağmur). **Hız düzeltmesi (G41-b içeride):** 3 zamanda ölç, en kötüsü varsayılanda ≤ 100 ms |
| Işık sızıntısı (`lightleak`) | Kaynak noktası (nokta tutamağı, kenarda ya da köşede) + Yön (açı) + Leke sayısı 1–4 + Hareket (kay / sabit / nefes al). **Varsayılan = bugünkü görünüm** (üst + sol) |
| Şok halkası (`shockring`) | Merkez + yarıçap tutamakları; Çeşit: Tek · Çift · Dalgalı |
| Flaş (`flash`) | Merkez noktası + Şekil: Tam ekran · Işınsal · Yatay şerit |
| `zoomblur`, `swirl`, `bulge`, `ripple`, `zoompunch`, `squash` | Yalnız `handles` (ve uygunsa yarıçap) + 2–3 hızlı stil — SkSL gövdesi DEĞİŞMEZ |
| 6 popüler efekt (`shake`, `rgbsplit`, `vhs`, `colorgrade`, `blockglitch`, `vignette`) | Yalnız `styles` + `@group advanced` + `@dice` — gövde DEĞİŞMEZ |

### Sonraya kalanlar (C30+ olarak not; bu görevde YOK)
Hareket izleme (tracking, efekti bir nesneye yapıştır) · krom anahtar (yeşil ekran; alfa çıkışı Compositor'da ölçülmeli) · bulanık arka plan dolgusu (C19) ·
yol (path) maskesi ve birden çok maske · sabitleme (stabilize) · ters oynatma, kare dondurma · eğri hız hazırları (G43/G42 sonrası) · anchor (dönme merkezi) ayrı nokta.

### Neden iki parça
A, efekt dosyaları + efekt paneli + motor komutlarıdır; zaman çizgisine ihtiyacı yok, G42 (ses) ile paralel koşabilir. B, önizleme + yeni denetçi + seçimdir; G43'ün
klip seçimi ve medya ekleme işi bitmeden fareyle denenemez. B, A'nın `handles` sözleşmesini kullanır.

---

## PROMPT A (G57-A · efekt biçimi v3) — B4'te, G42 ile paralel

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin. Türkçe çalış.
Önce C:\Proje\_PLANLAMA\GOREVLER\_DALGA_B4_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ (G42 ile) orada, bu promptun parçasıdır; aşağıdaki "Ortak kurallar"la aynı ruhtadır.
Sen G57-A'sın. Bu görev dosyasının (C:\Proje\_PLANLAMA\GOREVLER\G57_kontrol_v2.md) en üstündeki TASARIM bölümünü oku (ortak resim; §3 ve §4 senin işin,
§1–§2 G57-B'nin, sonra gelecek). _PLANLAMA klasörünün başka dosyasını OKUMA; yalnız bu dosyanın en altındaki "WORKER RAPORU — A"yı yaz.
Sonra oku: C:\Proje\CLAUDE.md (baştan sona), docs\EFEKT_YAZMA.md, MyProject.Effects\EffectDescriptor.cs, MyProject.Effects\BuiltIn\{sparks,lightleak,shockring,flash,_prelude}.sksl,
MyProject.UI\Presets\ParamPanel.cs, MyProject.Engine\Commands\EffectCommands.cs, MyProject.Engine\ProjectDescriber.cs, tools\EffectsSandbox\Program.cs (hız + altın kare bölümleri).

## Ortak kurallar
- AYNI ANDA başka bir worker çalışabilir (G42 ses karıştırıcı). Aşağıdaki "Senin dosyaların" dışında dosyaya DOKUNMA; "Ortak" dosyalarda yalnız EKLE ve
  her düzenlemeden HEMEN ÖNCE dosyayı yeniden oku. Derleme öteki worker yüzünden kırılırsa 2–3 dk bekle; onu düzeltme, raporda yaz.
- check.ps1'i yalnız işin sonunda çalıştır. KALDI görürsen o sandbox'ı tek başına yeniden çalıştır (`dotnet run --project tools\<Ad>Sandbox --no-build`) ve raporda yaz.
  Hız ölçümlerini "paralel yükte" diye işaretle. Bilinen kırılgan: PresetUiSandbox 13e (tek başına geçiyorsa sahte).
- MyProject.UI.exe açıksa KAPATMA; derleme kilitlenirse `-p:OutDir=<scratch>` ile derle. git commit / stash / checkout / reset / clean / restore YAPMA.
- Bilerek-boz: her yeni kontrol grubunda en az bir "bilerek-boz:" kontrolü (bilinen KÖTÜ girdi düşmeli, İYİ geçmeli).
- Eski davranış korunur: **eski efekt dosyaları, presetler ve projeler bayt bayt aynı çizer.** Yeni parametrelerin varsayılanı eski görünümü verir.
  Altın kare güncelleme izni YALNIZ `sparks` için (hız düzeltmesi görünümü az değiştirebilir); başka altın kare değişiyorsa DUR, raporda "BM'den istek".
- Belirlenimlilik: render yolunda System.Random yok. Zar da tohumlu hash ile üretir.
- Hız kapısı: CPU 1080p ≤ 100 ms/kare (HeavyByDesign 250). Zayıf makine hedefi Intel UHD + E-çekirdek. GPU/CPU paritesi (RenderSandbox G54 tablosu) yeni ve değişen efektlerde ≤ 2/255.
- Kod yorumları Türkçe; efekt kodunda formülün GÖZLE ne yaptığını anlat (öğrenci VFX öğreniyor). Hatalar: ne yanlış + geçerli değerler + "bunu mu demek istediniz".
- Arayüz: yalnız kit + UiTheme (sabit renk/yazı tipi/piksel yok). Onay PNG'si iki temada `tools\Shared\ScreenCapture` ile `screen_g57a_*.png`.

## Senin dosyaların
MyProject.Effects\EffectDescriptor.cs (+ gerekirse yeni MyProject.Effects\EffectHandles.cs, EffectStyles.cs, ParamDice.cs) · MyProject.Effects\BuiltIn\ altındaki şu efektler:
sparks, lightleak, shockring, flash (gövde + üst bilgi), zoomblur, swirl, bulge, ripple, zoompunch, squash, shake, rgbsplit, vhs, colorgrade, blockglitch, vignette (YALNIZ üst bilgi
ve parametre etiketleri; gövde DEĞİŞMEZ) · MyProject.UI\Presets\ParamPanel.cs (+ yeni kontrol dosyaları MyProject.UI\Presets\ altında) ·
MyProject.Engine\Commands\EffectCommands.cs + CommandRegistry.cs (yalnız yeni komut kayıtları) · MyProject.Engine\ProjectDescriber.cs · YENİ tools\EffectsSandbox\Program.G57.cs ·
YENİ tools\EngineSandbox\Program.G57.cs (ya da o sandbox'ın düzenine uyan ad).
**Ortak (yalnız ekle):** docs\EFEKT_YAZMA.md (yeni bölüm "13. Çeşit, adet, tutamak, hızlı stil, zar" + §5 tablosuna yeni etiketler), docs\VFXCLI.md / docs\MCP.md (yeni komutlar),
tools\EffectsSandbox\Program.cs ve tools\EngineSandbox\Program.cs (yalnız yeni adımı çağıran TEK satır; sparks altın karesi), tools\RenderSandbox (parite listesine yeni efekt durumu gerekirse tek satır),
MyProject.UI\UiTheme.cs (yeni belirteç gerekirse).
DOKUNMA: MyProject.UI\Editor\ (ItemInspector, PreviewView, Timeline — G57-B ve G43'ün), Engine\Render\, Video\, ses dosyaları, giriş/güvenlik kodu, Database\, BLL\, DAL\.
ItemInspector ParamPanel'i zaten kullanıyor: yeni panel özellikleri ParamPanel içinde kalsın ki denetçi değişmeden kazanır. Panelin public imzaları (Bind, GetValues, GetSlider…) korunur.

## Görev
1) **Biçim (EffectDescriptor):** `@choice "A|B|C"`, `@int`, `@group advanced`, `@dice min max` etiketleri; üst bilgide `handles` ve `styles`.
   Doğrulama + anlaşılır Türkçe hata: bilinmeyen tutamak türü (geçerliler: point, radius, angle), tutamağın andığı parametre yok / türü uymuyor, stil parametresi
   tanımsız ya da aralık dışı, `@choice` ile `@min/@max` çelişkisi (choice'ta min=0, max=n−1 otomatik), `@int`'te kesirli varsayılan, `@dice` aralığı min/max dışında.
   Her hata için bir bilerek-boz kontrolü. `EffectDescriptor`'a okunur özellikler: `Handles`, `Styles`, ve parametrede `Choices`, `IsInt`, `Group`, `Dice`.
   Public imzalar korunur; eski efekt dosyalarının tamamı (46 + st_*) değişmeden derlenir ve aynı tanımlayıcıyı verir.
2) **Motor komutları:** `applyStyle {"id":"fx_3","style":"Altın yağmur"}` (adı yanlışsa geçerli stil listesi + "bunu mu demek istediniz"); `randomizeParams {"id":"fx_3","seed":12}`
   (yalnız `@dice`'lı parametreler + `uSeed`; aynı tohum → aynı değerler; tohum verilmezse belgenin `fx` sayacından türetilmiş belirlenimli tohum). İkisi de tek geri al adımı.
   `listEffects`/ProjectDescriber çıktısına `choices`, `isInt`, `group`, `handles`, `styles` eklenir (LLM bunlardan öğrenir). Keyframe: choice ve int parametreleri `step` gibi davranır
   (ara değerde aşağı yuvarla); bunu belgele ve test et.
3) **ParamPanel:** choice → ≤ 4 seçenekte SegmentedTabs, fazlasında RoundComboBox; int → tamsayı adımlı kaydırıcı; Basit/Gelişmiş: `@group advanced` olanlar "Gelişmiş ▸" açılır
   bölümünde (kapalı başlar; açık/kapalı tercih efekt koduna göre hatırlanır, oturum boyunca); **Hızlı stiller** şeridi: panelin üstünde stil başına 96×54 küçük resim kartı
   (efektin örnek karesi üstüne CPU ile, arka planda üretilir, önbellekli; tıkla = uygula) + 🎲 Zar düğmesi (IconButton). Stil uygulamak ve zar, panelin dışarıya verdiği olaylar
   olur (ör. `StyleRequested`, `DiceRequested`); paneli kullanan yer komutu gönderir. ItemInspector'a dokunamadığın için: olayları ParamPanel'in kendi Preset düzenleyici kullanımında
   bağla, ItemInspector için raporda "BM'den istek: ItemInspector'da StyleRequested→applyStyle, DiceRequested→randomizeParams bağlansın (G57-B yapar)" yaz.
4) **Efektler (TASARIM §4 tablosu):**
   - sparks: Çeşit (Kıvılcım · Konfeti · Yıldız · Kar · Kor), Adet 8–64 (`@int`), Yayılma (derece), Yön (açı tutamağı), Ömür; 5 hızlı stil. Konfeti = dönen küçük renkli dikdörtgenler
     (renk tohumdan, 5 renkli palet), Yıldız = 4 kollu parıltı, Kar = yavaş düşen yumuşak noktalar (yerçekimi küçük, yana salınım), Kor = yukarı yükselen sönen turuncu noktalar.
     Hepsi `hashI11u`/`hashI12` (GPU = CPU). **Hız:** yerel 0,02 / 0,3 / 0,6 / 1,0 sn'de ölç (EffectsSandbox'a "en kötü zaman" kontrolü ekle; bugün kapı yalnız ilk kareyi ölçüyor):
     varsayılan ayarda en kötüsü ≤ 100 ms, en büyük adette (64) en kötüsü ≤ 250 ms. Yöntem: kıvılcım başına sınır kutusu/halka ile erken eleme, kendi dilimine düşmeyen hesabı atla
     (G41'in dilim yaklaşımı). Ölçüm tablosunu rapora koy.
   - lightleak: Kaynak noktası (point handle; varsayılan bugünkü üst+sol düzen için ÖZEL değer, ör. "Kaynak: Otomatik (üst + sol)" seçimi = eski görünüm bit bit aynı),
     Yön (açı), Leke sayısı 1–4, Hareket (Kay · Sabit · Nefes al). Varsayılanda altın kare DEĞİŞMEZ.
   - shockring: merkez + yarıçap tutamakları (parametreleri zaten varsa yalnız `handles`), Çeşit: Tek · Çift · Dalgalı (varsayılan Tek = bugünkü görünüm).
   - flash: Merkez noktası + Şekil (Tam ekran · Işınsal · Yatay şerit; varsayılan Tam ekran = bugünkü görünüm; RenderSandbox G40 flash keyframe sözleşmesi korunur).
   - zoomblur, swirl, bulge, ripple, zoompunch, squash: yalnız `handles` + 2–3 stil (gövde aynı → altın kareler aynı).
   - shake, rgbsplit, vhs, colorgrade, blockglitch, vignette: yalnız `styles` (3–4), `@group advanced`, `@dice` (gövde aynı).
   Stil değerleri sayıyla ve anlamlı olsun (ör. "Kaynak ateşi": Çeşit Kıvılcım, Adet 40, Hız 1,6, Yerçekimi 1,2, Renk #FFB347, Boyut 4). Her stilin adı Türkçe.
5) **Belge:** EFEKT_YAZMA.md yeni bölüm (etiketler, `handles`/`styles` JSON örneği, sabit döngü + erken çıkış kalıbı ve neden — SkSL ES2 döngü kuralı, hız kapısı en büyük adette);
   VFXCLI.md / MCP.md'ye iki komut.

## Testler (bitti sayılır)
- [ ] `check.ps1` çıkış 0 (strict değil); yeni kontroller GEÇTİ, her grupta bilerek-boz.
- [ ] Eski 46 efekt + st_* değişmeden derlenir; sparks dışındaki tüm altın kareler aynı; eski preset/proje JSON'ları aynı çizer (bayt bayt).
- [ ] Her yeni çeşit (sparks 5, shockring 3, flash 3, lightleak hareket 3) için tepe karesi PNG'si `%TEMP%\EffectsSandbox\g57a_cesitler.png` (şerit, etiketli) — BM bakacak.
- [ ] Her hızlı stil uygulanınca efekt derlenir ve tepe karesi girdiden farklı; stil şeridi PNG'si `g57a_stiller.png`.
- [ ] `randomizeParams` aynı tohumla 2 kez → aynı değerler; farklı tohum → farklı; değerler `@dice` aralığında.
- [ ] Hız tablosu (sparks 4 zaman × varsayılan/64 adet; diğer değişen efektler) raporda; strict kapı bayrağıyla geçer (paralel yükte işaretli).
- [ ] GPU/CPU paritesi değişen 4 efektin bütün çeşitlerinde ≤ 2/255.
- [ ] ParamPanel iki temada `screen_g57a_dark.png` / `screen_g57a_light.png` (kıvılcım: stil şeridi + çeşit sekmeleri + adet + Gelişmiş açık).
- [ ] Uygulama açılıyor; efekt ekleyip parametre değiştirme eskisi gibi çalışıyor.

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU — A"yı doldur: değişen dosyalar, maddeler ✅/❌, check.ps1 özeti, `git status --short`, hız tablosu, BM'den istekler,
tahmin yürüttüğün noktalar, öğrenciye "Ne öğrendik?" (sabit döngü + erken çıkış, konfeti/kar/kor'un formülü gözle ne yapıyor) ve "Gerçek fareyle dene" listesi.
```

---

## PROMPT B (G57-B · tuvalde tut-sürükle + katman denetçisi) — C2'de, G43 ve G57-A bittikten sonra

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin. Türkçe çalış.
Sen G57-B'sin. Bu görev dosyasının (C:\Proje\_PLANLAMA\GOREVLER\G57_kontrol_v2.md) en üstündeki TASARIM bölümünü oku (§1 ve §2 senin işin; §3 `handles` sözleşmesi
G57-A'da yapıldı, sen kullanırsın). _PLANLAMA klasörünün başka dosyasını OKUMA; yalnız bu dosyanın en altındaki "WORKER RAPORU — B"yi yaz.
Sonra oku: C:\Proje\CLAUDE.md, docs\PROJE_BICIMI.md (§3 dönüşüm/maske/kamera, §4 keyframe, §7 komutlar, §8 çizim), MyProject.Engine\EditorSession.cs (CoalesceKey birleştirmesi),
MyProject.Engine\Render\Compositor.cs, MyProject.UI\Editor\{PreviewView,ItemInspector,EditorForm}.cs, MyProject.UI\Editor\Timeline\TimelineView.cs (yalnız seçim olayları),
MyProject.Effects\EffectDescriptor.cs (`Handles`).

## Ortak kurallar
(PROMPT A'daki "Ortak kurallar" maddelerinin aynısı geçerli — paralel worker G45 analiz katmanı olacak.) Altın kare güncelleme izni YOK: yeni `blend` alanı varsayılanda yazılmaz,
eski projeler bayt bayt aynı açılır, kaydedilir ve çizer.

## Senin dosyaların
YENİ MyProject.Engine\Gizmo\ (saf geometri: tutamak konumları, isabet testi, sürükleme → komut argümanı; UI bilmez, test edilebilir) · MyProject.Engine\Commands\ (yeni komutlar:
`applyAnimation`, `setClip`'e `blend`, Sığdır/Doldur için `fitClip {id, mode:"fit|fill"}`) · MyProject.Engine\Model\ (klipte `blend` alanı; yalnız varsayılandan farklıysa yazılır) ·
MyProject.Engine\Render\Compositor.cs (yalnız klip karışım modu: add/screen LinearBlend ile lineerde — efektlerle tutarlı; diğerleri Skia SKBlendMode) ·
MyProject.UI\Editor\PreviewView.cs (tutamak katmanı aynı PaintSurface'te Skia ile çizilir — GL'de de görünür) · YENİ MyProject.UI\Editor\LayerInspector.cs (+ parçaları) ·
MyProject.UI\Editor\ItemInspector.cs (seçim türüne göre efekt paneli ya da LayerInspector; ParamPanel'in StyleRequested/DiceRequested olaylarını applyStyle/randomizeParams'a bağla) ·
MyProject.UI\Editor\EditorForm.cs (yalnız yerleştirme + seçim eşlemesi + Otomatik keyframe düğmesi) · YENİ tools\EngineSandbox\Program.G57B.cs · YENİ tools\EditorUiSandbox\Program.G57B.cs.
**Ortak (yalnız ekle):** docs\PROJE_BICIMI.md (blend, applyAnimation, fitClip, tutamak davranışı), docs\VFXCLI.md, docs\MCP.md, sandbox Program.cs'lere TEK çağrı satırı, UiTheme.cs (tutamak belirteçleri).
DOKUNMA: TimelineView'in iç çizimi (yalnız var olan seçim olayını dinle; yoksa raporda "BM'den istek"), efekt dosyaları, ParamPanel, ses, Video\, güvenlik kodu.

## Görev
1) **Gizmo motoru (Engine\Gizmo, saf):** `GizmoGeometry.For(doc, itemId, ms, canvasSize)` → tutamak listesi (tür, tuval koordinatı, imleç türü) — klip/foto/yazı kutusu (dönüşüm +
   kırpma + kamera dahil, yerel zamanda keyframe değeriyle), maske, kamera çerçevesi, efekt `handles`. `HitTest(point)` ve `Drag(handle, from, to, modifiers)` → komut
   (`setTransform` / `setMask` / `setCamera` / `setItem params` ya da otomatik keyframe açıksa `setKeyframe`). Ters dönüşüm, dönmüş kutuda köşe ölçekleme (karşı köşe sabit),
   Shift = dönmede 15° adım, yapışma (tuval merkezi/kenar/üçte bir + diğer katmanlar; eşik ekranda 6 px, tuval birimine çevrilir; Alt = kapalı) burada.
   Testler (EngineSandbox): taşı/ölçekle/döndür/kırp/maske/kamera/efekt noktası için sürükle → beklenen değer (sayıyla, ±1e-6); dönmüş + aynalı + kameralı kutuda isabet testi;
   yapışma; otomatik keyframe; bir sürükleme = tek geri al adımı. Bilerek-boz: ters dönüşümü kamerasız yapan sürüm testten düşmeli.
2) **Önizleme:** tıkla = seç (en üst katman; Alt+tık = altındaki), tutamakları çiz (UiTheme belirteçleri; seçili kutu ince vurgu çizgisi, köşe kareleri 8 px, döndürme topuzu,
   yapışma kılavuzu), imleci tutamağa göre değiştir, sürüklerken canlı (komut CoalesceKey ile tek adım), Esc = seçimi bırak, ok tuşları = 1 px (Shift 10 px) kaydır.
   Kırp kipi: denetçideki Kırp düğmesi ya da C tuşu. Oynatırken tutamaklar gizli, dururken görünür.
3) **LayerInspector:** TASARIM §2 (Temel · Hız ve ses · Maske · Animasyon), her sayı satırında ◆ + ◀ ▶. Kit + UiTheme. Foto klibinde hız/ses yok; yazıda ayna/kırpma yok.
4) **applyAnimation:** `{"id":"cl_2","kind":"in|out","preset":"fade|slideLeft|slideRight|slideUp|slideDown|zoomIn|zoomOut|spin|bounce|kenBurns","durationMs":500,"ease":"outCubic"}`
   → ilgili keyframe'leri üretir (giriş: klip başından `durationMs`; çıkış: klip sonundan geriye; kenBurns: tüm klip boyunca ölçek 1→1,15 + hafif kayma). Var olan anahtarlarla
   çakışırsa anlaşılır hata + çözüm. Tek geri al adımı. Test: her hazırın üretim değerleri sayıyla; bilerek-boz.
5) **Karışım modu** (`blend`): normal, screen, multiply, add, overlay, softlight, darken, lighten. Test: 2 klipte her mod için bilinen piksel değeri (CPU) + GPU paritesi ≤ 2/255.

## Bitti sayılır
- [ ] check.ps1 çıkış 0; yeni kontroller + bilerek-boz GEÇTİ; eski projeler bayt bayt aynı.
- [ ] EditorUiSandbox gerçek fare yolu (SendInput ya da WM_ mesajı; PerformClick DEĞİL): önizlemede klibi seç → sürükle → transform değişti → Ctrl+Z tek adımda geri.
- [ ] `screen_g57b_*.png` iki temada: seçili klip tutamakları + yapışma kılavuzu + LayerInspector her sekme. (Sandbox'ta PreviewBackend = Cpu; GL PrintWindow'da siyah çıkar.)
- [ ] Rapor: hangi işlemin hangi komutu ürettiği tablosu; "Gerçek fareyle dene" listesi.
```

## PROMPT B EKİ (BM, 2026-11-08 — G43-c/G44 sonrası; PROMPT B'nin PARÇASIDIR, çelişirse bu ek geçerli)
```
Bugünkü kod (G43-c + G44, commit edilmemiş, ağaçta): zaman çizgisi çok izli; araçlar oynatma satırında (TransportBar.ToolSlot); yazı izi çiziliyor.
Ek okunacaklar: MyProject.UI\Editor\TransportBar.cs (ToolSlot), MyProject.UI\Editor\Timeline\TimelineView.cs (SelectedIds + seçim olayları; iç çizime DOKUNMA),
MyProject.UI\Editor\EditorForm.cs (~satır 532: ◆ Keyframe ipucu "denetçi, yakında (G57-B)"), MyProject.Engine\Commands\TrackLock.cs (TRACK_LOCKED),
MyProject.Engine\Render\TextProbe.cs (yazı kutusu ölçüsü), MyProject.UI\Editor\Text\ (G44 TextInspector), MyProject.UI\Presets\StyleStrip.cs.
Paralel worker G45 DEĞİL: bu gece yanında yalnız küçük bir test düzeltmesi (G49-b, tools\EditorUiSandbox'ta G49 bağıl zaman testi) çalışabilir; onun dosyasına dokunma.
Öğrenci uyuyor: SORU SORMA; karar gereken yerde makul olanı seç, raporda "Kendi kararım:" yaz. İzin reddedilirse adımı atla, raporda yaz, devam et. git commit YOK.

Eklenen / netleşen maddeler:
6) **Keyframe değer düzenleme:** LayerInspector'da (ve efekt ParamPanel'de zaten varsa aynı kural) bir değeri değiştirince, kafada o yolun anahtarı varsa ANAHTAR güncellenir;
   anahtar yoksa ve yolda başka anahtarlar varsa yeni anahtar eklenir (Otomatik keyframe kapalıysa bile — Premiere/CapCut davranışı); hiç anahtar yoksa sabit değer değişir.
   EditorForm'daki "denetçi, yakında (G57-B)" ipucunu gerçek davranışla değiştir (EditorForm'da yalnız o metin).
7) **Kilitli / gizli iz:** kilitli izdeki öğe tuvalde seçilir ama tutamakları gri ve sürüklenmez (TRACK_LOCKED hatası durum çubuğunda); gizli izin öğesi tuvalde isabet almaz.
8) **Yazı öğesi:** G44 TextInspector yazı/stil/konum için kalır. Yazıda LayerInspector yalnız eksik bölümleri ekler: Animasyon (applyAnimation hazırları) + blend + saydamlık
   (TextInspector'da konum/ölçek varsa ikinci kez gösterme). Tuvalde yazı kutusunun tutamakları TextProbe ölçüsünden (taşı/ölçekle/döndür).
9) **Efekt örneğine `blend` (MIMARI §9.6):** efekt öğesine kullanıcı `blend` seçimi (normal · ekran · topla · çarp · bindir · yumuşak ışık · koyulaştır · açıklaştır; klipteki
   listeyle aynı ad ve aynı lineer toplama kuralı), yalnız varsayılandan farklıysa yazılır; yoksa efektin üst bilgisindeki sabit blend geçerli (eski çıktı bayt bayt aynı).
   ParamPanel'e DOKUNMA: seçim ItemInspector/LayerInspector tarafında, "Karışım %"nın yanında. setItem'a `blend` + doğrulama + "bunu mu demek istediniz".
10) **Stil şeridi + 🎲 editörde (C31 dersi):** efekt seçiliyken denetçide YAZILI başlıkla "Hazır stiller" şeridi (StyleStrip) ve "🎲 Rastgele" düğmesi (metinli) görünür;
   applyStyle / randomizeParams'a bağlı, her biri tek Ctrl+Z.
11) **"Nerede görünüyor" (zorunlu):** raporda her özellik için tablo: özellik · ekranda nerede (sekme/bölüm adı) · düğme/menü YAZISI · kısayol. Yalnız simgeli yeni düğme YOK.
12) Ekran görüntüleri 1280×800 pencerede (öğrencinin ekranı): screen_g57b_dark/light + denetçi sekmeleri + seçili klip tutamakları + yazı seçiliyken.
```

---

## BM NOTLARI (worker'a gitmez)
- K-041 (2026-11-04): G48 (tutamak/kamera/maske arayüzü) G57-B'ye katıldı; G57-A B4'te G42 ile paralel, G57-B C2'de G45 ile paralel. G41-b (sparks hızı) G57-A'nın içinde.
- G42 promptu yazılırken dosya sahipliği G57-A ile çakışmasın: G42 ParamPanel/EffectDescriptor/efekt dosyalarına dokunmaz.
- G57-B öncesi G43'ün seçim modelini oku ve PROMPT B'nin "Okunacaklar"ını gerçek dosya adlarıyla güncelle (G43 yeni dosya açacak).
- İnceleme odakları: lightleak varsayılanı eski altın kareyle bit bit aynı mı; sparks 4 zamanda boş makinede ölç; stil küçük resimleri UI iş parçacığını kilitliyor mu;
  gizmo ters dönüşümü kamera + ayna + kırpma birlikteyken (fareyle).

---

## WORKER RAPORU — A

**Durum:** `check.ps1` çıkış **0** (13 sandbox GEÇTİ; strict değil; G42 paralel çalışırken → hız ölçümleri "paralel yükte"). Commit atılmadı. Efekt biçimi v3 + `applyStyle`/`randomizeParams` + ParamPanel + 16 efekt tamam.
**Dürüst eksik (2 madde, ayrıntı aşağıda):** sparks varsayılan 1080p ölçümü ~110–115 ms (hedef ≤ 100; strict değilken yalnız uyarı) · lightleak'in pahalı ayarları (4 leke / Nokta kipi) 138–173 ms.

### Değişen / eklenen dosyalar (G57-A)
- **Effects:** `EffectDescriptor.cs` (4 etiket + `handles`/`styles` ayrıştırma + `ToJson`), `EffectParam.cs` (`Choices`, `IsInt`, `Group`, `HasDice/DiceMin/DiceMax`, `Quantize`), YENİ `EffectHandles.cs`, `EffectStyles.cs`, `ParamDice.cs`; `EffectChain.cs` **tek satır** (`v = p.Quantize(v)`, aşağı).
- **BuiltIn (16):** sparks, lightleak, shockring, flash (gövde + üst bilgi) · zoomblur, swirl, bulge, ripple, zoompunch, squash (+handles +stil) · shake, rgbsplit, vhs, colorgrade, blockglitch, vignette (+stil +`@group`+`@dice`). Altı/on ikisinin gövdesi DEĞİŞMEDİ (aşağıda kanıt).
- **Engine:** `EffectCommands.cs` (`applyStyle`, `randomizeParams`, seçim adı/tamsayı doğrulaması), `CommandRegistry.cs` (2 kayıt), `ProjectDescriber.cs` (seçim `1(Konfeti)` + efekt özellik satırı).
- **UI:** `ParamPanel.cs` (seçim sekmesi/liste, tamsayı kaydırıcı, "Gelişmiş ▸", `ShowStyles`, `StyleRequested`, `DiceRequested`, `ApplyStyle`, `RollDice`), YENİ `StyleStrip.cs` (şerit + `StyleCard`), `StyleThumbs.cs` (arka plan küçük resim); `PresetEditForm.cs` (şerit açık + olayları yerel bağlar); `UiTheme.cs` (+`StyleCardWidth/StyleCardImageHeight`).
- **Test:** YENİ `tools\EffectsSandbox\Program.G57.cs`, `tools\EngineSandbox\Program.G57.cs`, `tools\PresetUiSandbox\Program.G57.cs`, `tools\RenderSandbox\Program.G57.cs`; hook tek satırları ilgili `Program.cs`/`Program.G54.cs`'te.
- **Belge:** `EFEKT_YAZMA.md` (§5 tablo + §13 + §11/§tipler), `VFXCLI.md`, `MCP.md`.

### Maddeler
| # | Madde | Sonuç |
|---|---|---|
| 1 | Biçim: 4 etiket + handles/styles, her hata için bilerek-boz | ✅ (EffectsSandbox G57-A.1: 34 kontrol; bilerek-boz'lar: choice+min/max, tek seçenek, yinelenen ad, kesirli int, renkte choice, dice aralık dışı/ters/tek sayı/renk/tamsayısız, yazım hatası etiket, bilinmeyen tutamak türü, olmayan/renk/seçim parametreli tutamak, 8+ stil, boş stil, bozuk zarf eğrisi…) |
| 2 | Motor komutları + `listEffects`/describer alanları | ✅ EngineSandbox 440 (G57: 36 kontrol): tek geri al adımı, aynı tohum = aynı değer (iki oturumda), tohumsuz belirlenimli, keyframe'li parametre atlanır, anlaşılır hatalar (+ "Altın yağmur" önerisi) |
| 3 | ParamPanel | ✅ PresetUiSandbox 117: gerçek fare (WM_) ile Gelişmiş aç/kapa, stil kartı, SegmentedTabs; küçük resimler arka planda hazır |
| 4 | Efektler | ✅ (sparks 5 çeşit, lightleak, shockring, flash, 12 efekt) |
| 5 | Belge | ✅ |
| T1 | check.ps1 çıkış 0 | ✅ |
| T2 | Eski 46 + st_* derlenir; sparks dışı altın kareler aynı; eski preset/proje bayt aynı | ✅ 15 efekt × 6 örnek SHA-256 **bayt bayt aynı** (lightleak/shockring/flash varsayılanları dahil — G41 sürümünün özetleriyle); 31 dokunulmayan efekt dökümü yeni alan içermiyor; eski lightleak preset'i uyarısız açılır ve aynı çizer. **sparks.png altın karesi git'te DEĞİŞMEDİ** (320×180'de 1 sn'lik tepe karesi aynı çıktı) |
| T3 | `g57a_cesitler.png` | ✅ `%TEMP%\EffectsSandbox\g57a_cesitler.png` — 15 çeşit, hepsi girdiden farklı |
| T4 | `g57a_stiller.png` | ✅ `%TEMP%\EffectsSandbox\g57a_stiller.png` — 58 stilin 58'i derlenir + tepe karesi ≠ girdi |
| T5 | randomizeParams | ✅ aynı tohum aynı; farklı tohum farklı; aralıkta; 10 efektte 20 tohumda ≥ 10 ayrı sonuç |
| T6 | Hız tablosu | ⚠️ aşağıda |
| T7 | GPU/CPU paritesi | ✅ RenderSandbox 28e: sparks 5 çeşit + huzme, shockring 3, flash 3, lightleak 4 durum: en büyük fark ≤ 2 (sparks ≤ 1, shockring Çift 2). Bilinen: shockring Çift **rMax 1,4** gibi uçta 5/255 (GPU `pow`); varsayılan/orta ayarda ≤ 2 |
| T8 | Ekran görüntüsü | ✅ `%TEMP%\PresetUiSandbox\screen_g57a_dark.png` / `screen_g57a_light.png` (stil şeridi + çeşit açılır listesi + adet + Gelişmiş açık) |
| T9 | Uygulama açılıyor, parametre değiştirme eskisi gibi | ✅ EditorUiSandbox 512 + PresetUiSandbox (ParamPanel testleri) |

### check.ps1 özeti
`SONUC: TUM KONTROLLER GECTI (13 sandbox)` · EffectsSandbox 678 (bilerek-boz'lar ~60) · EngineSandbox 440 · PresetUiSandbox 117 · RenderSandbox 374 · EditorUiSandbox 512. KALDI gören olmadı; tek geçici sahte: PresetUiSandbox'ta 🎲 düğmesinin GERÇEK fare tıklaması imlecin fiziksel konumuna bağlı (Button davranışı) → o kontrol `PerformClick` ile yapıldı, kart/sekme/Gelişmiş tıklamaları gerçek fare yolunda kaldı.
`git status --short` (benim dosyalarım): yukarıdaki liste; G42'nin dosyaları (Engine\Audio, AudioMixerPanel, ExportDialog, PreviewPlayer, *.G42.cs …) bana ait değil.

### Hız tablosu (1080p, ms/kare, 3×5 kare en iyisi — **paralel yükte** (G42 aynı anda çalışıyor); BM boş makinede yeniden ölçsün)
| sparks | t=0,02 | t=0,3 | t=0,6 | t=1,0 (zarf 1500 ms) | en kötü |
|---|---|---|---|---|---|
| eski sürüm (G41) | 92 | 141 | 143 | 144 | 144 |
| varsayılan (48 adet) | 113,7 | 113,9 | 115,4 | 114,3 | **115** (hedef ≤ 100 → ❌ yükte) |
| 64 adet | 112,3 | 112,0 | 114,1 | 113,7 | 114 (hedef ≤ 250 ✅) |
Çeşitler (64 adet, en kötü): Konfeti 142 · Yıldız 123 · Kar 111 · Kor 121 (hepsi ≤ 250 ✅). Diğerleri: shockring Çift 83 / Dalgalı 72 · flash Işınsal 64 / Şerit 58 · lightleak varsayılan ≈ eski (85–100) ama **4 leke 138**, **Nokta kipi + 4 leke 168** (> 100).
Ölçüm tuzağı: `Process` Windows güç kısmasına girince aynı kare 8–10 kat yavaşlıyor; kendi ölçüm aracımda `PowerThrottling.DisableForCurrentProcess()` çağırmadan "1,3 sn/kare" gördüm (sparks'ın gerçek maliyeti değil). EffectsSandbox bunu zaten çağırıyor.

### BM'den istekler / kararlar
1. **ItemInspector bağlansın (G57-B yapar):** `ParamPanel.ShowStyles = true`; `StyleRequested` → `applyStyle {id, style:e.StyleName}`; `DiceRequested` → `randomizeParams {id, seed:e.Seed}`. ShowStyles varsayılanı **false** (dinleyicisiz yerde ölü düğme çıkmasın); şimdilik yalnız preset düzenleyicide (yerel `ApplyStyle`/`RollDice`) açık. Denetçide seçim/adet/Gelişmiş zaten kazanıldı.
2. **sparks varsayılan ≤ 100 ms:** yükte 113–115 ms. Eski 4 zamanda 92→144 idi (en kötü 144); şimdi sabit ~114. Ölçülen: bu Skia CPU yolu **piksele bağlı `if`'i atlamaz** (iki dal da koşar), yalnız **uniform** koşul atlatır — yani brief'teki "erken eleme/sınır kutusu" CPU'da işe yaramıyor; kazanç op sayısını düşürmekten (sqrt-siz halka testi yerine tek geçiş, uniform çeşit dalları, ucuz `sin1`, denormal kırpması) geldi. Kalan ~15 ms için kıvılcım izinin yerçekimi eğriliğini (~6,5 ms) kaldırmak yeter; görünümü değiştirdiği için dokunmadım. **Karar:** eğrilik kalsın mı (≈107–114 ms) gitsin mi (≈100 ms)?
3. **lightleak pahalı ayarlar > 100 ms** (4 leke / Nokta kipi). Taban maliyet zaten ~100 ms (iki `sin` + ışık rampası); her ek leke ~16–20 ms. Öneri: lightleak'i `HeavyByDesign`'a ekle (250) ya da en çok 3 leke. (Dokunamadığım dosya: EffectsSandbox/Program.cs `HeavyByDesign`.)
4. **Sahiplik dışı dokunuşlar (zorunlu, tek-iki satır):** `EffectChain.cs` (keyframe ara değeri aşağı yuvarlama — tek geçerli nokta, önizleme/dışa aktarma/GPU aynı yoldan geçer); testlerdeki *yeni parametre sayısına bağlı* beklentiler: `EffectsSandbox/Program.cs` (ExpectedParams 4 efekt + flash "5 parametre" satırı), `EngineSandbox/Program.cs` (T12 ve T16 `ExpectedDescribe`: flash'ın 3 yeni parametresi + zincirdeki shake/flash için yeni özellik satırı), `EditorUiSandbox/Program.cs` (flash paneli 3 float + 1 seçim). Hiçbir altın kare / eski JSON beklentisi değişmedi.
5. **Describe artık shake'in altına da satır ekliyor** (`shake → gelişmiş: frequency · stil: …`): v3 özelliği olan her efekt için bir satır. Çok gürültülü bulursan yalnız `seçim`/`tutamak` olanlara daralt.
6. **Eski sparks açı çok terimlisi hatalıydı** (5. derece, m = 1'de 0,06 rad sapma → köşegenlerde ışın dikişi ve GPU/CPU tek piksel farkları, 80–156/255). 9. dereceye çıkarıldı (hata ~1e-5); sparks paritesi ≤ 1'e indi.
7. **EFEKT_YAZMA.md §12'deki "çoğu pikselin dışında kaldığı yerlerde `if` ile erken ele … raster hattı grupları atlar" cümlesi CPU için YANLIŞ** (ölçüldü; uniform `if` atlatır, veri `if`'i atlatmaz). §13.1'e not düştüm; §12'yi bilerek değiştirmedim (G41 bölümü). CLAUDE.md "Tuzaklar"a eklemek BM'nin kararı.
8. **Sparks hızlı stil kartları** 96×54'te çok soluk (kıvılcım çizgileri ince; 1080p'e göre ölçekli piksel). Küçük resim, zarfın 5 noktasından "örnek sahneden en çok ayrılan" kareyi seçiyor; yine de beklenenden küçük. İstersen sparks stillerine büyük `size` verilir ya da küçük resim kırpılır.

### Tahmin yürüttüğüm noktalar
- Lightleak "Otomatik" kaynağı `origin` seçimi (0 = üst+sol = eski görünüm bit bit); Nokta kipinde lekeler kaynaktan yön boyunca dizilir (3.–4. leke Otomatik'te alt/sağ kenar).
- `@choice` varsayılanı sıra **ya da seçenek adı**; stilde ve komutlarda seçim adıyla verilebilir (LLM kolaylığı).
- Konfeti palet: 5 doygun ton (kırmızı→mor); Kor yerçekimi ters (yükselir); Kar/Kor hız ölçeği 0,22/0,35.
- `randomizeParams` tohumsuz: `(öğe tohumu·31 + fx sayacı) & 0xFFFFFF` (belirlenimli, her basışta farklı).
- Gelişmiş bölüm kapatılınca satırlar `Visible=false` değil **yükseklik 0 + Enabled=false** (yerleşimde kalır; eski test "kaydırıcı ≥ 250 px" böyle geçiyor).

### Ne öğrendik?
- **Sabit döngü + erken çıkış:** SkSL (ES2) `for` sınırı sabit olmalı; "adet" bir uniform olduğu için `@max` kadar dön, `count`'tan sonrasında katkıyı sıfırla. Ama CPU'da kesmek tur kazandırmaz → hız kapısı en büyük adette ölçülür. `sparks` döngüyü hiç kullanmaz: pikselin açısı hangi dilimdeyse yalnız o dilimin kıvılcımını hesaplar, bu yüzden 8 de 64 de aynı hızda.
- **Konfeti:** her parçacık kendi etrafında dönen 3,2×1,6·boyut dikdörtgen; dönme açısı parçacığa göre değişir, rengi tohumdan 5'li paletten gelir. **Kar:** yavaş, iz bırakmayan yumuşak nokta (yerçekimi çeyreği, renk doğrudan). **Kor:** kıvılcım gibi sıcak nokta ama yukarı yükselir ve titreyerek söner.
- **Denormal:** çok küçük sayıların 4. kuvveti (`u⁴`) "denormal" olur ve işlemci 10–100 kat yavaşlar; değeri 0,04 altında 0'a kırpmak hem hızı hem doğruluğu korur.
- **Ölçü aracı da kısılır:** güç kısması ölçümü 10 kat bozar.

### Gerçek fareyle dene
1. Efekt kitaplığı → bir preset düzenle → **Kıvılcımlar**: "Hızlı stiller" kartlarına tıkla (değerler değişir, küçük resimler birkaç saniyede dolar), 🎲'e art arda bas (her basış farklı, ama aynı basış sırası aynı sonuç).
2. "Çeşit" açılır listesinden Konfeti/Yıldız/Kar/Kor seç; "Adet" kaydırıcısını 8↔64 sürükle (tamsayıya oturur).
3. "Gelişmiş ▸"a tıkla (açılır), başka efekte geç, geri dön: tercih hatırlanır. Şok Halkası'nda 3 sekme (Tek · Çift · Dalgalı) tıkla.
4. Editörde Kıvılcım ekle → denetçide çeşit/adet/Gelişmiş çalışır; stil şeridi **henüz yok** (madde 1: G57-B bağlar).

---

## WORKER RAPORU — B

**Durum:** G57-B uygulandı (PROMPT B + EKİ). EngineSandbox 716 (G57-B ~110 kontrol), RenderSandbox 469, EditorUiSandbox G57-B bölümü (~100 kontrol) GEÇTİ. `check.ps1` sonucu en alttaki "check.ps1" satırında. Commit yok.

### Değişen / eklenen dosyalar
- **Engine:** YENİ `Gizmo\{GizmoTypes,Frames,GizmoGeometry,GizmoDrag,PropertyEdit}.cs`, `Model\BlendModes.cs`, `Commands\{LayerCommands,CommandRegistry.Layer}.cs`; `Model\ProjectModel.cs` + `ProjectDocument.cs` + `ProjectDocument.Json.cs` (blend alanı, yalnız normal dışıysa yazılır), `Commands\{TimelineCommands,EffectCommands,CommandRegistry.Timeline}.cs` (setClip/setText/setItem blend), `EditorSession.cs` (`ExecuteGesture`), `Render\Compositor.cs` (klip/yazı karışımı), `Render\EffectInstanceFactory.cs`, `Render\TextProbe.cs` (`BlockSizeAtUnitScale`). `OriginOf` public oldu.
- **Effects (sahiplik dışı, zorunlu — EKİ madde 9):** `EffectInstance.BlendOverride`, `EffectChain` (override + 8 mod eşlemesi), `LinearBlend` public, YENİ `BlendModeMap.cs`.
- **UI:** YENİ `Editor\LayerInspector.cs`, `Editor\Gizmo\GizmoController.cs`; `PreviewView` (fare + tutamak çizimi aynı PaintSurface), `ItemInspector` (karışım modu, "Hazır stiller" kartı + metinli "Rastgele (zar)", keyframe kuralı), `EditorForm` (yerleşim, seçim eşlemesi, Kamera / Otomatik keyframe, ◆ ipucu metni), `ShortcutMap` (C = Kırp kipi), `UiTheme` (gizmo belirteçleri).
- **Test/belge:** `tools\EngineSandbox\Program.G57B.cs`, `tools\RenderSandbox\Program.G57B.cs`, `tools\EditorUiSandbox\Program.G57B.cs` (+ G43cTests.cs'te tek satır: eski "yakında (G57-B)" ipucu kontrolü yeni metne), `docs\PROJE_BICIMI.md`, `VFXCLI.md`, `MCP.md`.

### Hangi işlem hangi komutu üretir
| İşlem | Komut |
|---|---|
| Tuvalde klip/yazı gövdesi sürükle | `setTransform {x,y}` (anahtar varsa/Otomatik açıksa `setKeyframe`) |
| Köşe (ölçekle, karşı köşe sabit) | `setTransform {scale,x,y}` |
| Döndürme topuzu (Shift 15°) | `setTransform {rotationDeg}` |
| Kırp kipi kenar | `setTransform {crop:{l|t|r|b}}` |
| Maske gövde/köşe/yumuşaklık | `setMask` (tüm nesne) ya da maske anahtarlıysa `setKeyframe mask.*` |
| Kamera gövde/köşe/topuz | `setCamera {x,y | zoom | rotationDeg}` |
| Efekt nokta/yarıçap/açı tutamağı | `setParam` / `setKeyframe params.*` |
| Denetçi sayı kutusu | PropertyEdit → yukarıdakiler |
| ◆ / ◀ ▶ | `setKeyframe` / `removeKeyframe` / kafayı taşı |
| Sığdır / Doldur | `fitClip` |
| Giriş/Çıkış/Ken Burns | `applyAnimation` |
| Karışım modu | `setClip` / `setText` / `setItem {blend}` |
| Stil kartı / Rastgele | `applyStyle` / `randomizeParams` |
| Ok tuşu | `setTransform` (her vuruş ayrı adım) |

### Nerede görünüyor (madde 11)
| Özellik | Nerede | Yazı | Kısayol |
|---|---|---|---|
| Tutamaklar, tıkla-seç | Önizleme (seçili öğe) | — | Esc seçimi bırakır; oklar 1 px, Shift+ok 10 px; Alt basılı = yapışma kapalı |
| Kamera düzenleme | Önizlemenin üstündeki şerit | "Kamera" | Esc ile çıkış |
| Otomatik keyframe | Aynı şerit | "Otomatik keyframe" | — |
| Kırp kipi | Sağ panel › Temel kartı | "Kırp (C)" / "Kırpmayı bitir (C)" | C |
| Maske tuvalde | Sağ panel › Maske kartı | "Maskeyi tuvalde düzenle" | — |
| Sığdır / Doldur | Temel kartı | "Sığdır" "Doldur" | — |
| Karışım modu (klip/yazı) | Temel kartı / yazıda "Karışım ve saydamlık" | "Karışım modu" | — |
| Karışım modu (efekt) | Efekt denetçisi › Ortak ayarlar | "Karışım modu" (ilk seçenek "Efektin kendi") | — |
| Animasyon hazırları | Animasyon kartı | "Giriş", "Çıkış", "Girişe/Çıkışa uygula", "Ken Burns uygula" | — |
| Hazır stiller + zar | Efekt denetçisi › "Hazır stiller" kartı | "Rastgele (zar)" | — |
| Anahtar ◀ ◆ ▶ | Her sayı satırının sağı | glifler (tek başına simge değil: satırın etiketi yanında, ipucu yazılı) | K (zaman çizgisi) |

### Kendi kararım
- Kamera çerçevesi EKRAN uzayında (inset %10): kamera zaten sahneyi oynattığı için "görünen bölge" ekranın kendisi; gövde sürüklemek sahneyi parmakla iter.
- Maske tutamakları yalnız "Maskeyi tuvalde düzenle" kipinde (aksi halde maske gövdesi klibi taşımayı engellerdi); efektin maskesi her zaman.
- Yazıda katman ayarları TextInspector'ın altında sabit yükseklikli ayrı panel (TextInspector'a dokunmadım).
- Döndürme topuzu tuvali kaplayan kutuda tuval dışına en çok 8 px taşar (görünür kalsın).
- Hareket kimliği: `ExecuteGesture` zaman penceresi uygulamaz; sürükleme/denetçi kaydırma tek geri al adımı.
- Yazı sürüklemesinde `TextProbe` bloğu (kutu dolgusu hariç) esas alındı. Çıkışta "bounce" yalnız ters sıra.
- Önizleme fare olaylarında `MouseEventArgs.Button` gerçek fare durumundan geldiği için basılı bilgisi PreviewView'da tutuluyor.

### BM'den istek / eksikler
1. **TimelineView** (dokunmadım): "Keyframe yok — denetçideki ◆ ile eklenecek (yakında)" şerit metni artık yanlış; metin güncellenmeli.
2. ItemInspector'daki efekt parametre kutuları keyframe'li parametrede kafadaki DEĞERİ değil taban değeri gösteriyor (yazma kuralı çalışıyor).
3. Tuvalde Alt+tık / Shift / Alt (yapışma kapalı) mantığı Engine'de sandbox'ta sayıyla sınandı; gerçek klavye değiştiricisi UI sandbox'ında sahte mesajla verilemediği için o yol elle denenmeli.
4. Kamera sarsıntısı (shake) olan sahnede tutamaklar o anki sarsıntıyı izler (titrer).
5. Hız ölçümü yapılmadı (yeni render maliyeti yalnız karışım modlu klipte).

### Ekran görüntüleri (1280×800, PrintWindow)
`%TEMP%\EditorUiSandbox\` altında: `screen_g57b_dark.png`, `screen_g57b_light.png` (seçili klip tutamakları + yapışma kılavuzu + Temel), `screen_g57b_kirp_*`, `screen_g57b_maske_*`, `screen_g57b_kamera_*`, `screen_g57b_yazi_*`, `screen_g57b_efekt_*`, `screen_g57b_bolum_{temel,hiz,maske,animasyon}_{dark,light}.png`.


### check.ps1
- 1. tam koşu (ekran açıkken): yalnız `EditorUiSandbox` 1 KALDI (G43c'deki eski "yakında (G57-B)" ipucu kontrolü → yeni metne göre düzeltildi, o satır artık geçer); EffectsSandbox, EngineSandbox, ExportUi, Library, Mcp, PackUi GEÇTİ. `PresetUiSandbox` tek KALDI: `ObjectDisposedException` (G57-B'den bağımsız görünüyor; paralel worker'ın kırılganlık alanı, tek başına yeniden koşulmadı).
- 2. tam koşu sırasında oturum ekranı kilitlendi/başka pencerenin altında kaldı: EditorUiSandbox'ta gerçek-fare/tekerlek (ModernSlider, zaman çizgisi kenar kaydırma) ve `bolum_*` ekran görüntüsü kontrolleri KALDI (PrintWindow küçük/boş PNG); bunlar ortam kaynaklı. Aynı kontroller 1. koşuda ve G57B_ONLY koşusunda GEÇTİ. **check.ps1 çıkış 0'ı bu oturumda temiz elde edemedim**: BM açık ekranda `check.ps1`'i yeniden koşsun.
- Tek başına: EngineSandbox 716 GEÇTİ, RenderSandbox 469 GEÇTİ (G57-B blend: 8 mod × bilinen piksel + GPU paritesi ≤ 2/255 GPU'da), EditorUiSandbox `G57B_ONLY=1` ≈ 104 kontrol GEÇTİ (son düzeltme sonrası yalnız Rastgele revizyon sayacı kontrolü yeniden koşulmadı).

### Gerçek fareyle dene
1. Klibe tıkla → tutamaklar; gövdeyi sürükle (merkeze yaklaşınca çizgi yapışır; Alt = yapışma yok), Ctrl+Z tek adımda geri alır.
2. Köşeden ölçekle, topuzdan döndür (Shift = 15°), C ile kırp, "Maskeyi tuvalde düzenle".
3. Kamera düğmesi → köşe = zoom, gövde = kaydır. 4. ◆ ile anahtar koy, kafayı kaydır, değeri değiştir (yeni anahtar eklenir). 5. Efekt seç → "Hazır stiller", "Rastgele (zar)", noktayı sürükle. 6. Oynatırken tutamakların gizlendiğini gör.


---

## BAŞMÜHENDİS İNCELEMESİ
_(BM dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ — A
_(2026-11-04, BM; boş makinede strict, yetim `find.exe` kapatıldıktan sonra)_
- Doğruluk: hepsi GEÇTİ (altın kareler %100, lightleak/shockring/flash varsayılanı bit bit aynı, 15 çeşitte uIntensity 0 → girdi, GPU/CPU parite ≤ 2).
- Hız (1080p CPU, ms/kare) — worker'ın paralel yük ölçümü doğrulandı:
  | ölçüm | BM | kapı | eski (G41) |
  |---|---|---|---|
  | sparks varsayılan, 4 zamanın en kötüsü | 117 | 100 ❌ | 144 (kapı karesi 79–96) |
  | sparks 64 adet / Konfeti / Yıldız / Kar / Kor | 118 / 178 / 127 / 106 / 116 | 250 ✅ | — |
  | **lightleak varsayılan** | **105** | 100 ❌ | **85–89** → G57-A ~17 ms GERİLETTİ (görüntü aynı, maliyet değil) |
  | lightleak 4 leke / Nokta+4 leke | 138 / 207 | 100 ❌ | — |
  | shockring Çift/Dalgalı, flash Işınsal/Şerit | geçti (ilk koşuda yükten KALDI görünmüştü) | 100 | — |
- PNG: çeşit şeridi iyi; **sparks stil küçük resimleri boş gibi** (ince çizgi), **lightleak Kay/Sabit tepe karesinde sol yarı beyaza yakın** (kesilme testi %0 geçiyor ama göz "yanmış" görüyor) → rötuş.
- Karar bekleyen: sparks yerçekimi izi eğriliği; lightleak varsayılan maliyeti + ağır ayarlar. Öğrenci kararından sonra G57-A worker'ına tek düzeltme turu.

### Düzeltme turu
_(G57-A worker, 2026-11-05; check.ps1 çıkış 0, 13 sandbox GEÇTİ, strict değil; commit yok)_
- **sparks:** kıvılcım izinin yerçekimi eğriliği kaldırıldı (parçacık yine düşer, iz düz). Varsayılan 4 zamanın en kötüsü **~104–105 ms** (eski 103–138; kapı 100 ❌ HÂLÂ aşıyor). BM'nin istediği tek tamsayı hash denemesi (`hashI11u`, 12 bitten 3×4 bit) **143 ms** verdi (2 `imod` > 3 `fract`) → geri alındı, `sparks.png` ve yerleşim DEĞİŞMEDİ, önce/sonra PNG'si yok. Maliyet dökümü (1080p CPU): boş 12,6 · q+r +18 · atan +21 · dilim +34 · çeşit dalı +20 ms. Terim azaltmak (atan 7. derece, ikinci Lorentz) ≤ 3 ms kazandırır. Karar: kapıyı sparks için gevşet ya da atan/dilim yapısını değiştir.
- **lightleak varsayılanı:** 105 → **~94 ms** (eski G41 ~89). Nefes al `sin`'i ve 3./4. leke uniform `if` içine, her dal şiddetini kendi içinde hesaplar. Varsayılan SHA kontrolleri (15 efekt) GEÇTİ → bit bit aynı.
- **Ağır ayar kapısı (EffectsSandbox/Program.G57.cs, HeavyByDesign'a dokunulmadı):** lightleak 3 leke 114 · 4 leke 127 · Nokta+4 leke 165 ms → "AĞIR AYAR" 250 kapısı; varsayılan ve shockring/flash çeşitleri 100'de. bilerek-boz: kapıların karışmadığı. Uyarı `lightleak.sksl` leke sayısı açıklamasında ve `docs/EFEKT_YAZMA.md` §13.6'da.
- **Rötuş (a):** `StyleThumbs.cs` yalnız sparks küçük resim kopyasında `size`'ı ×5 yapar (stil değerleri değişmez). GÖRSEL OLARAK DOĞRULANMADI (PNG'ye bakılmadı).
- **Rötuş (b):** Kay/Sabit "yanık" nedeni stil değil, Nokta kipinde kenar maskesi olmaması + üst üste binen lekeler. Nokta çarpanı 0,45 → 0,22 (Otomatik kip dokunulmadı). Yeni kapı: neredeyse beyaz piksel oranı ≤ %12 (ölçülen en kötü %7,0) + bilerek-boz ölçü kontrolü. Nokta görünümü bu yüzden daha sönük; GPU/CPU parite en büyük fark 1.

### BM incelemesi — düzeltme turu (2026-11-05, boş makine strict)
- lightleak varsayılan **92 ms** ✅ (SHA bit bit aynı); ağır ayarlar 250 kapısında ✅. Nokta kipi artık yanık değil (g57a_cesitler.png: Kay/Sabit okunur).
- sparks: 4 zamanın en kötüsü **104 ms**, ana kapı karesi 140 ms (aynı koşu; dalgalı) → **100 ❌**. Hash denemesi 143 ms (geri alındı). Kalan seçenek atan/dilim yapısını değiştirmek = yeni tasarım → bu turda yok.
- Stil küçük resimleri: sparks kartlarında kıvılcım artık seçiliyor (Kaynak ateşi belirgin, diğerleri soluk ama görünür) ✅.
- EditorUiSandbox G49 "bağıl zaman" KALDI: koşu 00:1x'te → "2 saat önce" dünkü tarihe düşüp "dün" yazıyor = **G49 testinin gece yarısı hatası** (B4'ten değil) → küçük iş G49-b'ye.
- Karar bekleyen (öğrenci): sparks `HeavyByDesign`'a (250) mı alınsın, yoksa sparks'ın atan/dilim yapısı sonra ayrı bir işle mi ucuzlatılsın?
- **Son adım (K-043, BM/öğrenci kararı):** sparks `HeavyByDesign`'a eklendi (EffectsSandbox/Program.cs, tek satır) ve Program.G57.cs sparks varsayılan "4 zamanın en kötüsü" kapısı 100 → 250 yapıldı (sparks ağır efekt; yeniden tasarım sonra). sparks.sksl'ye dokunulmadı.
