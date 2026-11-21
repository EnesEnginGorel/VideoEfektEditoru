# G67-b · Düzeltme listesi (D5 incelemesinden)

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D6 (G63 ‖ G67-b) |
| Kaynak | SESSION_LOG Oturum 17 "G67-b düzeltme listesi", G67 BM incelemesi |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D6_ORTAK.txt dosyasını oku (o seni D1 ortak kurallarına yönlendirir). Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev — yedi küçük düzeltme (sırayla; her biri test + bilerek-boz)
a. **Dışa aktarma hazır ayarı alt seçimleri:** MyProject.UI\Export\ExportDialog'da "Hazır ayar" Instagram Reels (CRF 20, ≤1920) seçiliyken Kalite hâlâ "Yüksek (CRF 18)",
   Çözünürlük "Kaynak" gösteriyor. Hazır ayar seçilince Kalite/Çözünürlük/ses kontrolleri hazır ayarın DEĞERLERİNİ göstersin ve kilitlensin (soluk, devre dışı,
   yanlarında "Hazır ayardan" ipucu); "Özel"e dönünce kullanıcının son özel seçimi geri gelsin. Kontrollerde hazır ayarın değerine karşılık gelen seçenek yoksa
   (ör. CRF 20) seçeneğe "CRF 20 (hazır ayar)" gibi bir öğe gösterilsin — kendi kararın, raporda. Gönderilen ExportOptions değerleri DEĞİŞMEZ (zaten doğruydu), yalnız görüntü.
b. **"shorts" hazır ayarı:** MyProject.Engine\Render\ExportPresets.cs'te `shorts` satırı yok (iletişim TikTok değerlerini kullanıyor). Ekle: YouTube Shorts = yükseklik ≤ 1920, CRF 20,
   AAC 192k, sınırlayıcı açık (reels/tiktok ile aynı değerler ama ayrı ad); `Names` dizisine ekle; vfxcli/MCP'nin `--preset` doğrulaması bu listeden okuyorsa otomatik gelir
   (okumuyorsa raporda "BM'den istek"; vfxcli/vfxmcp dosyalarına bu dalgada DOKUNMA). İletişim "YouTube Shorts" → `shorts`. docs\VFXCLI.md'de hazır ayar listesi varsa bir kelime EKLE.
c. **Bölmede Blend + UntilEnd kopyası:** TimelineCommands splitAt/SplitEffect (efekt ve klip bölme) sağ parçaya `Blend` (G57-B kullanıcı karışımı; efekt öğesinde BlendOverride/blend alanı)
   ve zarf `UntilEnd` bayrağını KOPYALAMIYOR. İki parça da aynı değerleri taşısın (modülatör kopyasının yanına). UntilEnd'li efekt bölününce SOL parça artık "sona kadar" değil,
   bölme noktasında biter (süresi sabitlenir); SAĞ parça untilEnd'i taşır — mantığını yorumla. Test: blend = screen + untilEnd efekt böl → değerler doğru; geri al → tek öğe, bayt aynı belge.
d. **Kombolar tablosu sütunu:** MyProject.UI\Packs\PackManagerView.cs (ve PackEditForm.cs) öğe tablosunda sütun başlığı "Preset" → "Ayar" (arayüz terimi; DB/kod adları aynı).
   Eski PackUi/Library testleri bu metni arıyorsa, yalnız o beklenen METNİ güncelle ve raporda listele.
e. **dipwhite küçük resmi:** MyProject.UI\Editor\Transitions\TransitionThumbRenderer.cs (Geçiş sekmesi kartları): beyaz zemine geçen "dipwhite" küçük resminde ad beyaz yazıldığı için görünmüyor.
   Ad etiketi her küçük resimde okunsun: altta UiTheme'den yarı saydam koyu şerit (ya da etiketin arkasındaki ortalama parlaklığa göre koyu/açık metin; kendi kararın).
   Ölçüt: etiket metni ile arkası arasında kontrast ≥ 4.5:1 — 14 geçişin hepsi için kodla ölç (ortalama zemin rengi ile metin rengi, WCAG formülü). PNG: screen_g67b_transitions_{dark,light}.png.
f. (İsteğe bağlı, zaman kalırsa) **SegmentedTabs PillPadding:** MyProject.UI\Controls\SegmentedTabs.cs'te seçili hap ile metin arasında yatay iç boşluk UiTheme'den bir belirteç olsun
   (sabit piksel değil); editör sol paneli Efekt·Ayar·Kombo·Geçiş metinleri hiçbir temada kırpılmasın. Eski ThemeUi/EditorUi testleri değişmeden geçmeli.
g. **VideoSandbox kararsız iptal testi:** "iptal öncesi ffmpeg çalışıyor" kontrolü bazen KALDI (kısa kaynakta ffmpeg iptalden önce bitiyor). Testi kararlı yap: daha uzun sentetik kaynak
   (ör. lavfi testsrc 20 sn) ve/veya iptali "ilk ilerleme olayı geldi" anında ver; zaman uyumuna (Thread.Sleep sabiti) güvenme. Testi 10 kez arka arkaya tek başına koş → 10/10 GEÇTİ, raporda yaz.

## Okunacak dosyalar
- MyProject.UI\Export\ExportDialog.cs (+ klasördekiler), MyProject.Engine\Render\ExportPresets.cs, MyProject.Engine\Commands\TimelineCommands.cs (splitAt, modülatör kopyası),
  MyProject.Engine\Model\Timeline.cs (yalnız OKU: EffectItem/ClipItem alanları, EnvelopeSpec.UntilEnd), MyProject.UI\Packs\PackManagerView.cs + PackEditForm.cs,
  MyProject.UI\Editor\Transitions\TransitionThumbRenderer.cs + TransitionsView.cs, MyProject.UI\Controls\SegmentedTabs.cs, MyProject.UI\UiTheme.cs (yalnız OKU, belirteç EKLE),
  tools\VideoSandbox\ (iptal testi), test desenleri: tools\EngineSandbox\Program.G67.cs, tools\ExportUiSandbox\Program.G67.cs

## DOKUNMA
- _DALGA_D6_ORTAK.txt sahiplik dışı her şey (Effects\BuiltIn, Engine\Keying, ProjectLint, vfxcli, vfxmcp, LayerInspector, ItemInspector, PreviewView, EditorForm = G63'ün).
- Giriş/güvenlik kodu, Database\, BLL\, DAL\. _PLANLAMA\ (yalnız WORKER RAPORU). git commit ATMA.

## Bitti sayılır
- [ ] dotnet build 0 hata; EngineSandbox G67b + ExportUiSandbox G67b (gerçek fare; kilitliyse BİLGİ) GEÇTİ, her maddede bilerek-boz
- [ ] PNG: screen_g67b_export_reels_{dark,light}.png (Reels seçili, Kalite/Çözünürlük hazır ayar değerini gösteriyor) + geçiş küçük resimleri; hepsi %TEMP%\G67b_png\'ye kopyalı
- [ ] Eski testler değişmeden GEÇTİ (değişen beklenen metinler raporda tek tek); VideoSandbox iptal testi 10/10
- [ ] check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu)

## Bitince
WORKER RAPORU: değişen dosyalar, a–g ✅/❌ (f isteğe bağlı), `git status --short`, sorunlar, "Kendi kararım:", "BM'den istek:", öğrenciye 3–5 cümle "Ne öğrendik?"
(ör. kontrast oranı nasıl hesaplanır; zamanlamaya bağlı test neden kararsızdır).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Bak: hazır ayar → Özel geçişinde kullanıcı seçimi geri geliyor mu; gönderilen ExportOptions değişmedi mi; UntilEnd sol parça mantığı; 14 geçiş kontrast ölçümü.

---

## WORKER RAPORU
**Sonuç:** a–g ✅ (f dahil). check.ps1 çıkış kodu 1: yalnız **EffectsSandbox** ve **McpSandbox** KALDI, ikisi de G63'ün (colorkey) yarım işi (EffectsSandbox: "16 yerleşik efekt" sayımı + "dokunulmayan 31 efekt" kontrolü `colorkey` yüzünden; McpSandbox: "video: color yeşil perde" kapsama kontrolü). Benim dokunduğum alanlardaki sandbox'lar (Engine 1270, ExportUi 105, ThemeUi, Timeline, Video, vb.) GEÇTİ. Hız uyarıları paralel yükte alındı.

**Değişen dosyalar:** MyProject.UI\Export\ExportDialog.cs, MyProject.Engine\Render\ExportPresets.cs, MyProject.Engine\Commands\TimelineCommands.cs, MyProject.UI\Packs\PackManagerView.cs + PackEditForm.cs, MyProject.UI\Editor\Transitions\TransitionThumbRenderer.cs, MyProject.UI\Controls\SegmentedTabs.cs, MyProject.UI\UiTheme.cs (yeni belirteçler), docs\VFXCLI.md, tools\VideoSandbox\Program.cs, tools\EngineSandbox\Program.cs + Program.G67b.cs (yeni), tools\ExportUiSandbox\Program.cs + Program.G67b.cs (yeni).

**a ✅** Hazır ayar seçilince Çözünürlük/Kalite tek öğeye iner ("≤ 1920p (hazır ayar)", "CRF 20 (hazır ayar)"), kilitli + "Hazır ayardan" ipucu; ses satırına "AAC 192k · sınırlayıcı açık (hazır ayardan)". Özel'e dönünce eski öğeler + elle seçim geri gelir (gerçek fare testi). ExportOptions değişmedi. PNG: screen_g67b_export_reels_{dark,light}.png.
**b ✅** `shorts` satırı + Names; vfxcli doğrulaması Apply'dan geldiği için otomatik; docs\VFXCLI.md'ye "shorts" eklendi.
**c ✅** TimelineCommands: klip Blend + efekt Blend + UntilEnd sağ parçaya; sol parça UntilEnd=false, zarf bölme noktasında biter. Testte geri al → belge bayt bayt aynı.
**d ✅** "Preset" → "Ayar" (PackManagerView, PackEditForm). Eski testler bu metni aramıyordu: değişen beklenen metin yok.
**e ✅** Her küçük resme koyu yarı saydam şerit + beyaz ad (UiTheme.ThumbLabel* belirteçleri). 14 geçişin en kötü WCAG kontrastı 8,0:1 (dipwhite), diğerleri ~16,9:1; şeritsiz beyaz resimde 1,0:1 (bilerek-boz). PNG: screen_g67b_transitions_{dark,light}.png. Hepsi %TEMP%\G67b_png\ içinde.
**f ✅** UiTheme.PillPaddingX (=Space3=12, eski görünüm aynı); eski ThemeUi/EditorUi testleri değişmeden geçti.
**g ✅** Kök neden: kesme bulunmayan videoda ffmpeg `out_time_us=N/A` yazar, ilerleme yalnız en sonda gelir ve 60 sn'lik dosya ~1 sn'de biter. Kaynak -c copy ile ~10 dk'ya uzatıldı; iptal ffmpeg süreci başlayınca (LastProcessId değişince) verilir, sabit Sleep yok. `VFX_ONLY=G32CANCEL` (VFX_REPEAT, vars. 10) ile tek başına **10/10 GEÇTİ**.

**git status --short** (benimkiler + G63'ün): yukarıdaki "Değişen dosyalar" + G63 dosyaları (colorkey.sksl, Engine\Keying, ProjectLint, vfxcli, vfxmcp, LayerInspector, ItemInspector, PreviewView, EditorForm, EffectsSandbox/McpSandbox) + `_PLANLAMA` dosyaları.

**Sorunlar:** ekran kilitliydi → PNG'ler PrintWindow ile (BM kilitsiz koşsun). Gerçek fare testi (WM_ mesajı) çalıştı. VideoSandbox iptal testi %TEMP%\VideoSandbox'ta ~512 MB geçici dosya üretir.

**Kendi kararım:** (1) Hazır ayarda sekmeler tek öğeye indirildi (4. öğe eklemek dar iletişimde taşardı). (2) Ses anahtarı kilitlenmedi (hazır ayar IncludeAudio'yu belirlemiyor), yalnız not yazıldı. (3) Ad şeridi küçük resmin içine çizilir (renderer'da), kart altındaki ad olduğu gibi kaldı; şerit/yazı temadan bağımsız sabit koyu/beyaz. (4) UntilEnd yalnız efekt izinde geçerli; klip içi efektte bayrak JSON'dan gelirse aynı kural uygulanır. (5) Test erişimi için ExportDialog'a iki internal özellik eklendi.

**BM'den istek:** tools\vfxmcp\VfxTools.cs:190 `preset` enum'u sabit (reels, tiktok, youtube) ve açıklaması; "shorts" eklenmeli (bu dalgada dokunulmadı). docs\MCP.md:113 preset listesi de aynı. EffectsSandbox/McpSandbox KALDI'ları G63 bitince yeniden koşulmalı.

**Ne öğrendik?** WCAG kontrastı: her renk doğrusal ışığa çevrilir, L = 0,2126R + 0,7152G + 0,0722B; oran = (açık L + 0,05) / (koyu L + 0,05); metin için ≥ 4,5 gerekir. Beyaz üstüne beyaz 1:1'dir, koyu şerit bunu 8:1'e çıkarır. Kararsız test: "bir olay gelince iptal et" derken olayın hiç gelmeyebileceğini ya da işin çoktan bitmiş olabileceğini düşünmedik; zamanlamaya güvenen testler makine hızına göre sallanır. Çözüm, işi test süresinden çok uzun yapıp iptali doğrudan "süreç başladı" durumuna bağlamaktır.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme

**2026-11-21 BM:** ✅ ONAY. a–g hepsi; BM strict'te Engine/ExportUi/Video GEÇTİ. PNG: Reels seçiliyken "≤ 1920p (hazır ayar)", "CRF 20 (hazır ayar)" kilitli ✅; geçiş küçük resimlerinde ad şeridi okunuyor ✅.
BM isteği yapıldı: tools\vfxmcp\VfxTools.cs preset enum'una + docs\MCP.md'ye "shorts" (McpSandbox 134 GEÇTİ). Not: geçiş kartlarında ad iki kez (şerit + alt yazı) ve "Silme" kartı ızgarada kaymış → küçük, sonraki küçük işler listesine.
