# G14 · Presetlerim: hareketli önizleme kartları + düzenleme ekranında canlı önizleme

| Alan | Değer |
|---|---|
| Dalga | 5 |
| Bağımlılık | G19 ✅, G08 ✅ |
| Boyut | orta (effort high: ayrı render iş parçacığı) |
| Durum | 📝 prompt hazır |

> F-011. CRUD ekranını sunumda etkileyici yapar: her preset bir kart, üstüne gelince efekt örnek karede döngüde oynar.
> G12 ile AYNI ANDA çalışır; ortak dosyalar: `UiTheme.cs` (ikisi de yalnız EKLER) ve `MyProject.Engine\Render\SampleFrame.cs` (içerik iki promptta BİREBİR aynı).
> G12'nin dosyaları: `MyProject.UI\Effects\`, Editor\ (LibraryPanel, EditorForm, EditorEffectSource, EditorLibraryBridge), `EffectTrial.cs`, `IEffectSource.cs`, vfxcli, ShaderUiSandbox.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi oku (özellikle "İş parçacığı", "Kare tamponları", "Arayüz (WinForms) kuralları", "Test"). Bu promptla çelişirse bu prompt geçerlidir.
- Okuyacağın hazır kod: MyProject.Engine\Preview\PreviewPlayer.cs (KENDİ iş parçacığı + komut kuyruğu + Dispose kalıbı — aynı kalıbı izle),
  Render\Renderer.cs (Prepare(belge) + RenderFrame(in, out, w, h, kareDizini)), Render\RenderService.cs (RenderFrameToPng: belge → Renderer akışı),
  EditorSession.cs + `tools\vfxcli\bin\Debug\net48\vfxcli.exe commands` çıktısı (addEffect: effect, startMs, params, envelope, seed, label),
  ProjectDocument.cs (CreateEmpty), TimeMap.cs, IEffectSource.cs; MyProject.UI\Presets\PresetManagerForm.cs, PresetEditForm.cs, ParamPanel.cs
  (GetValues → {"params","envelope"}, ValuesChanged), MyProject.UI\Editor\EditorEffectSource.cs (Create → yerleşik + kullanıcı efektleri),
  EditorLibraryBridge.cs (RefOf: yerleşik "shake", kullanıcınınki "user/<code>" — aynı kuralı uygula), UiTheme.cs; tools\PresetUiSandbox\Program.cs.
- AYNI ANDA başka bir worker (G12 · shader editörü) çalışıyor. Onun dosyaları: MyProject.UI\Effects\, MyProject.UI\Editor\ altındaki her şey,
  MyProject.Engine\Render\EffectTrial.cs, MyProject.Engine\IEffectSource.cs, tools\vfxcli, tools\ShaderUiSandbox, EngineSandbox, UserMainForm/AdminMainForm.
  Bunlara DOKUNMA (EditorEffectSource.Create'i yalnız ÇAĞIR). Ortak iki dosya:
  * MyProject.UI\UiTheme.cs — yalnız YENİ üye EKLE, mevcut üyeyi değiştirme/silme; düzenlemeden HEMEN önce dosyayı yeniden oku (o da ekliyor olabilir).
  * MyProject.Engine\Render\SampleFrame.cs — içeriği aşağıda BİREBİR verildi. Dosya yoksa bu içerikle oluştur; varsa (G12 yazmış olabilir) içerik
    aynıysa DOKUNMA; farklıysa değiştirme, raporda yaz.
- check.ps1'i G12 de çalıştırabilir: aynı anda iki check.ps1 ortak %TEMP% klasörlerini silip sahte KALDI üretebilir. KALDI görürsen önce tek başına
  ilgili sandbox'ı yeniden çalıştır; raporda belirt. G12 yeni bir sandbox (ShaderUiSandbox) ekliyor; yarım hâli check.ps1'de kalırsa raporda yaz.
- MyProject.UI.exe açıksa (öğrenci deniyor olabilir) KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Görev (neden)
Presetlerim ekranındaki tablo yerine KART ızgarası: her kart 160x90 küçük resim (preset, sabit bir örnek karede zarfın tepe anında) + preset adı +
efekt adı. Fare kartın üstüne gelince küçük resim efekti ~1 sn'lik döngüde OYNATIR (CapCut/Premiere efekt tarayıcısı gibi). Preset düzenleme
penceresinde kaydırıcılar oynadıkça 320x180 canlı önizleme. Videoya gerek yok: örnek kare matematikle çizilir (SampleFrame).
İş parçacığı kuralı (K-025): Skia nesneleri (Renderer, derlenmiş efektler) YALNIZ ThumbnailRenderer'ın KENDİ tek iş parçacığında yaşar; editörün
önizleme iş parçacığıyla hiçbir şey paylaşılmaz; UI'ya bitmiş BGRA bayt dizileri verilir, Bitmap'e UI iş parçacığında çevrilir.

## 1) Engine — MyProject.Engine\Render\SampleFrame.cs (ORTAK dosya, birebir bu içerik)
--- SampleFrame.cs başı ---
using System;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Videosuz yerlerde (preset kartları, shader editörü) efektleri göstermek için matematikle çizilen sabit örnek kare.
    /// Skia kullanmaz (her iş parçacığında çağrılabilir); aynı boyut = bayt bayt aynı kare (belirlenimli).
    /// Gökyüzü geçişi + güneş (parlaklık/renk efektleri görünsün), dama zemin (bozma efektleri görünsün),
    /// sol üstte kırmızı/yeşil/mavi şeritler (renk kayması görünsün).
    /// </summary>
    public static class SampleFrame
    {
        /// <summary>BGRA, satır satır, opak. Çağıran tamponu verir (en az width*height*4 bayt).</summary>
        public static void Fill(byte[] bgra, int width, int height)
        {
            if (bgra == null) throw new ArgumentNullException("bgra");
            if (width <= 0 || height <= 0 || bgra.Length < width * height * 4)
                throw new ArgumentException("Tampon en az " + width + "x" + height + "x4 bayt olmalı.", "bgra");

            float sunX = 0.72f * width, sunY = 0.32f * height, sunR = 0.13f * height;
            float cell = height / 9f;
            int i = 0;
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float r, g, b;
                    if (v < 0.62f)
                    {
                        // Gökyüzü: tepede koyu mavi (#1E3A6E), ufukta turuncu (#F2A65A) — dikey doğrusal geçiş
                        float t = v / 0.62f;
                        r = Lerp(30, 242, t); g = Lerp(58, 166, t); b = Lerp(110, 90, t);
                        // Güneş: yarıçapı karenin %13'ü, kenarı ~1.5 px yumuşak daire (#FFE08A)
                        float dx = x + 0.5f - sunX, dy = y + 0.5f - sunY;
                        float s = Clamp01((sunR - (float)Math.Sqrt(dx * dx + dy * dy)) / 1.5f + 0.5f);
                        r = Lerp(r, 255, s); g = Lerp(g, 224, s); b = Lerp(b, 138, s);
                        // Sol üstte üç dikey şerit: kırmızı, yeşil, mavi (her biri genişliğin %6'sı)
                        if (u >= 0.06f && u < 0.24f && v >= 0.12f && v < 0.48f)
                        {
                            int k = Math.Min(2, (int)((u - 0.06f) / 0.06f));
                            r = k == 0 ? 230 : 20; g = k == 1 ? 210 : 20; b = k == 2 ? 230 : 20;
                        }
                    }
                    else
                    {
                        // Zemin: koyu yeşil (#2E5E3A) dama tahtası; kare kenarı = yüksekliğin 1/9'u, açık kareler %25 parlak
                        bool light = (((int)(x / cell) + (int)(y / cell)) & 1) == 0;
                        float m = light ? 1.25f : 1f;
                        r = 46 * m; g = 94 * m; b = 58 * m;
                    }
                    bgra[i++] = (byte)(b + 0.5f);
                    bgra[i++] = (byte)(g + 0.5f);
                    bgra[i++] = (byte)(r + 0.5f);
                    bgra[i++] = 255;
                }
            }
        }

        private static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        private static float Clamp01(float x) { return x < 0f ? 0f : (x > 1f ? 1f : x); }
    }
}
--- SampleFrame.cs sonu ---

## 2) Engine — MyProject.Engine\Render\ThumbnailRenderer.cs (UI bilmez)
  public sealed class ThumbnailRequest { string Key; string EffectRef; JObject Values /* {"params":{..},"envelope":{..}} ya da null */; bool Loop; int Width; int Height; }
  public sealed class ThumbnailResult : EventArgs { string Key; bool Loop; int Width; int Height; IList<byte[]> Frames; int FrameIntervalMs; string Error; }
  public sealed class ThumbnailRenderer : IDisposable
  - ctor(IEffectSource effects): KENDİ arka plan iş parçacığını başlatır (IsBackground, ad "ThumbnailRender"); Renderer'ı O iş parçacığında kurar.
  - void Request(ThumbnailRequest r): kuyruğa atar. Aynı (Key, Loop) için bekleyen istek varsa YERİNE geçer (son kazanır — kaydırıcı sürüklenirken
    eski istekler boşuna çizilmesin). void CancelPending(). Tanı: int PendingCount, int RenderedCount.
  - event EventHandler<ThumbnailResult> Ready — RENDER iş parçacığında tetiklenir (belgeye yaz: UI BeginInvoke ile alır).
  - Çizim: belge = ProjectDocument.CreateEmpty(fps "1000/1" → kare dizini = milisaniye; bu sayede zarfın tepe anını tam ms'de yakalarız) +
    EditorSession addEffect {effect: EffectRef, startMs: 0, params, envelope, seed: 1234 (belirlenimli: aynı preset = aynı küçük resim)} →
    Renderer.Prepare → girdi = SampleFrame (boyut başına BİR kez doldurulup saklanır), çıktı tamponu yeniden kullanılır.
      * Durağan (Loop=false): tek kare, an = envelope.attackMs (zarf 1 → efekt en güçlü). Efektin zarfı yoksa efektin varsayılan zarfı.
      * Döngü (Loop=true): L = min(attackMs + holdMs + decayMs + 300, 2000) ms; 15 kare/sn → kare sayısı n = max(6, round(L·15/1000));
        i. kare anı = round(i·1000/15) ms; FrameIntervalMs = 67. (Son 300 ms efektsiz: döngü başa sararken "nefes" alır.)
  - Sonuç kareleri istek başına BİR kez ayrılır (kullanıcı hızında; video kare döngüsü değil). İç döngüde girdi/çıktı tamponu yeniden kullanılır.
  - Hata (bilinmeyen efekt, derlenemeyen kullanıcı efekti, geçersiz parametre): Ready yine tetiklenir, Frames boş, Error = Türkçe tek satır. İstisna sızmaz,
    iş parçacığı ölmez.
  - Dispose: iş parçacığını durdurur, ≤ 1 sn'de Join, Renderer'ı O iş parçacığında bırakır.

## 3) UI — MyProject.UI\Presets\PresetCard.cs : UserControl
  - Boyut: genişlik UiTheme.ThumbWidth (160) + 2·Gap, yükseklik ThumbHeight (90) + 2 satır metin. Üstte küçük resim (henüz yoksa UiTheme.MutedText ile
    "…" yazan boş kutu; hata varsa küçük resim yerine kısa hata metni + tooltip'te tamamı), altta preset adı (UiTheme.BoldFont, AutoEllipsis), efekt adı
    (UiTheme.MutedText). Seçiliyken UiTheme.CardSelectedBackground/CardSelectedText (LibraryPanel ile aynı anlam).
  - Fare üstüne gelince: döngü küçük resmi yoksa iste; gelince Timer(FrameIntervalMs) ile kareleri sırayla göster; fare çıkınca durağan kareye dön,
    Timer dur. Tek tık = seç (olay), çift tık = düzenle (olay). Klavye: ok tuşlarıyla seçim kartlar arasında gezer (form yönetir), Enter = düzenle, Delete = sil.
  - Bitmap'ler: BGRA → Bitmap (Format32bppArgb/PArgb, LockBits ile tek kopya) UI iş parçacığında; kart Dispose'ta Bitmap'ler bırakılır (GDI sızıntısı yok).
  - Test için public: bool HasStill, bool IsAnimating, int ShownFrameIndex, void SimulateHover(bool on).

## 4) UI — PresetManagerForm: tablo → kart ızgarası
  - DataGridView yerine FlowLayoutPanel (AutoScroll, WrapContents) içinde PresetCard'lar. Ara kutusu, düğmeler (Yeni · Düzenle · Kopyala · Sil · Yenile),
    durum satırı, boş metin ("Henüz presetiniz yok — 'Yeni' ile başlayın.") AYNEN kalır. Public API AYNEN kalır ve aynı anlama gelir: RowCount (= kart sayısı),
    ReloadList(search), SelectById, BuildDeleteConfirmText, DeleteSelected, Confirm. PresetUiSandbox'taki mevcut kontroller GEÇMEYE DEVAM etmeli.
  - Form bir ThumbnailRenderer sahibidir (EditorEffectSource.Create() ile; form kapanınca Dispose). Efekt başvurusu: preset.EffectDefinitionId →
    EffectLibraryService.GetEffects() satırı → yerleşikse Code, kullanıcınınki "user/" + Code (bir kez okunup sözlükte tutulur).
  - Liste yenilenince her kart için durağan küçük resim istenir. Önbellek (form ömrü boyunca): anahtar = presetId + "|" + ParamValuesJson'un özeti;
    durağanlar hepsi tutulur, döngüler en son kullanılan 8 preset (LRU) — 50 presette bellek ≈ 50·57 KB + 8·~1,7 MB ≈ 17 MB. "Yenile" önbelleği boşaltır.
  - Ready olayı → BeginInvoke → ilgili kart (form kapandıysa/IsDisposed ise yok say).
  - Pencere 960x640'ta en az 4 sütun kart sığsın; yeniden boyutlanınca kartlar akar.

## 5) UI — PresetEditForm: canlı önizleme
  - Formun sağına (ya da ParamPanel'in üstüne; düzeni sen seç, 1280x800 ekranda kesilmesin) 320x180 önizleme: seçili efekt + ParamPanel değerleri,
    sürekli DÖNGÜDE oynar (Loop=true, Timer). ValuesChanged ya da efekt değişince 200 ms sonra (debounce) yeni döngü istenir; gelene kadar eski
    döngü oynamaya devam eder (titreme/boş kare yok). Form kendi ThumbnailRenderer'ını tutar ve kapanınca Dispose eder.
  - Test için public: bool PreviewHasFrames, int PreviewRequestCount.

## 6) UiTheme (yalnız EKLE)
  ThumbWidth = 160, ThumbHeight = 90, PreviewThumbWidth = 320, PreviewThumbHeight = 180 ve gerekirse kart kenar/boşluk sabitleri (mevcut Gap katları).

## 7) Testler — tools\PresetUiSandbox'a ekle (mevcut son kontrol numarasından devam et; mevcut kontroller değişmeden geçmeli)
  DB'siz (ThumbnailRenderer + SampleFrame, BuiltInEffectSource ile):
  a. SampleFrame 160x90 iki kez → bayt bayt aynı; (0,0) pikseli ≈ #1E3A6E (±3).
  b. invert durağan küçük resmi ≈ 255 − SampleFrame (ortalama mutlak fark < 3); flash durağanı örnek kareden belirgin parlak (ortalama parlaklık farkı > 30).
  c. Belirlenimlilik: aynı istek iki kez → bayt bayt aynı (shake + filmgrain).
  d. shake döngüsü: kare sayısı = formüldeki n (varsayılan zarfla hesapla), FrameIntervalMs 67; ilk kare ile tepe karesi FARKLI, son kare ≈ örnek kare (zarf bitti).
  e. Son kazanır: aynı Key ile 20 istek art arda (Values farklı) → Ready ≤ 3 kez gelir ve sonuncusu en son istenen değerle çizilmiş.
  f. Hata: EffectRef "yok_boyle" → Ready, Frames boş, Error "bilinmeyen" içerir; ardından geçerli istek yine çizilir (iş parçacığı yaşıyor).
  g. Dispose ≤ 1 sn; sonra Request istisna fırlatmaz (yok sayar).
  h. İş parçacığı: Ready olayındaki Thread.CurrentThread.Name == "ThumbnailRender" (UI iş parçacığı değil); Renderer o iş parçacığında kuruldu.
  i. Hız (bilgi; VFX_PERF_STRICT=1 iken kapı): 16 yerleşik efektin durağan küçük resimleri toplam < 1500 ms (ilk derlemeler dahil).
  UI (gerçek DB, mevcut test kullanıcısı/temizlik kalıbı):
  j. 3 preset → 3 kart (RowCount 3); arama "sert" → 1 kart; ≤ 5 sn içinde (mesaj döngüsü dönerken) tüm kartlarda HasStill.
  k. SimulateHover(true) → ≤ 3 sn içinde IsAnimating ve ShownFrameIndex ilerliyor; SimulateHover(false) → durur, durağana döner.
  l. Seçim + Sil akışı kartlarla çalışıyor (mevcut silme kontrolleri kartlı hâlde geçiyor); çift tık olayı düzenlemeyi açıyor (Confirm/diyalog kancasıyla).
  m. PresetEditForm: ParamPanel değeri değişince ≤ 1 sn içinde PreviewRequestCount arttı ve PreviewHasFrames; 10 hızlı değişiklik → en fazla 3 istek çizildi.
  n. PNG (KENDİN BAK): preset_cards.png (en az 6 kart, biri seçili, biri hata kartı — örn. bozuk kullanıcı efektine bağlı preset ya da sahte EffectRef)
     ve preset_edit_preview.png (önizleme dolu). Kartlarda küçük resim 160x90 ezilmeden, ad/efekt adı kesik değil (uzunsa "…").

## DOKUNMA
- Engine'de yalnız: SampleFrame.cs (yeni, ortak), ThumbnailRenderer.cs (yeni). Renderer, PreviewPlayer, EditorSession vb. DEĞİŞMEZ (bir şey eksikse raporda yaz).
- BLL, DAL, Entities, Effects, Video. MyProject.UI'de yalnız Presets\ (PresetManagerForm, PresetEditForm, yeni PresetCard; ParamPanel'e yalnız gerekirse
  küçük EKLEME) ve UiTheme.cs (yalnız ekleme). G12'nin dosyaları (yukarıda). MyProject.UI.csproj (SDK tarzı, yeni dosyalar kendiliğinden derlenir).
- _PLANLAMA\ içinde yalnız bu dosyanın "WORKER RAPORU". git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (G12'nin yarım sandbox'ı yüzünden kalırsa: kendi sandbox'ların tek tek GEÇTİ + raporda açıklama)
- [ ] PresetUiSandbox yeni kontroller a–n GEÇTİ, ikinci koşuda da (DB temizliği); eski kontroller değişmeden GEÇTİ
- [ ] preset_cards.png ve preset_edit_preview.png yolları raporda; kendin baktın, gördüğünü 2 cümleyle yaz
- [ ] grep: Presets\ altında yeni Color.FromArgb / new Font( yok; ThumbnailRenderer dışında Skia türü (SK...) kullanan UI kodu yok
- [ ] i. maddenin süresi (ms) raporda

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, test çıktısı özeti, PNG yolları, süreler,
`git status --short`, belirsiz kalıp tahmin yürüttüğün noktalar, ve öğrenciye "Ne öğrendik?" (3–6 cümle: neden ayrı bir render iş parçacığı ve
"son istek kazanır" kuyruğu; neden küçük resim zarfın tepe anında alınır; fps'i 1000/1 yapınca kare dizininin milisaniyeye eşit olması).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- PNG'lere bak: kart ızgarası, hata kartı, seçili kart; düzenleme önizlemesi dolu.
- Elle: Presetlerim → fareyle kartların üstünden geç (takılma var mı, CPU), düzenlemede kaydırıcıyı sürükle (önizleme gecikmesi < ~300 ms).
- Bellek: 30+ presetle aç-kapa 5 kez → GDI nesne sayısı (Görev Yöneticisi) artmıyor mu.
- SampleFrame.cs G12 ile aynı mı; UiTheme.cs eklemeleri çakışmadan duruyor mu.
- Sonra (G15 ya da M2): editörün kütüphane panelindeki Presetler/Efektler kartlarına aynı küçük resimler (ThumbnailRenderer hazır).

---

## WORKER RAPORU
**Durum: ✅ tamamlandı** (commit atılmadı).

### Dosyalar
- Yeni: `MyProject.Engine\Render\SampleFrame.cs` (görevdeki içerik birebir; G12 bu dosyayı benden önce yazmamıştı), `MyProject.Engine\Render\ThumbnailRenderer.cs`,
  `MyProject.UI\Presets\PresetCard.cs`, `MyProject.UI\Presets\ThumbBitmap.cs` (BGRA → Bitmap, LockBits tek kopya).
- Değişen: `MyProject.UI\Presets\PresetManagerForm.cs` (tablo → FlowLayoutPanel kart ızgarası), `PresetEditForm.cs` (320x180 canlı önizleme),
  `MyProject.UI\UiTheme.cs` (yalnız ekleme: ThumbWidth/Height, PreviewThumbWidth/Height, CardTextLineHeight),
  `tools\PresetUiSandbox\Program.cs` + `.csproj` (Engine referansı, kontroller 13a–13n; Cleanup'a kullanıcı efektleri silme eklendi).

### Bitti sayılır
- ✅ check.ps1 → çıkış 0 (11 sandbox, ShaderUiSandbox dahil). Daha önce G12'nin yarım ShaderUiSandbox'ı yüzünden derleme düşmüştü; G12 düzeltince geçti. Ara bir koşuda VideoSandbox "Yetim ffmpeg süreci yok" ile KALDI verdi (paralel görev ffmpeg çalıştırıyordu); tam check.ps1'de geçti.
- ✅ PresetUiSandbox 30/30 GEÇTİ (eski 1–12 değişmeden; yeni 13a, b, c, d, e, f, f2, g, h, i, j, k, l, m, n, n2). Birden fazla koşuda (DB temizliği dahil) geçti.
- ✅ PNG'ler (kendim baktım): `C:\Users\Gly\AppData\Local\Temp\PresetUiSandbox\preset_cards.png` — 7 kart, "UI Flaş Sıcak" seçili (mavi), "UI Bozuk Efektli" hata kartı (siyah kutuda kırmızı "bilinmeyen efekt 'user/uibozuk'."); küçük resimler 160x90 ezilmeden, uzun ad "UI Çok Uzun Bir Preset A…" diye kesiliyor.
  `...\preset_edit_preview.png` — sağda 320x180 önizleme dolu ve flaşın solmaya başladığı efektli bir karede; kaydırıcılar sol sütunda 356 px (test 12 geçiyor).
- ✅ grep: `Presets\` altında `Color.FromArgb` / `new Font(` yok; UI'da `SK...` türü yok.
- ✅ 13i süresi: 16 yerleşik efektin durağan küçük resimleri toplam **246 ms** (ilk derlemeler dahil; kapı < 1500, VFX_PERF_STRICT=1 ile ayrıca koşturulmadı).

### Test çıktısı özeti
13a SampleFrame belirlenimli, (0,0)≈#1E3A6E · 13b invert farkı 0.00, flash +109 parlaklık · 13c shake/filmgrain bayt bayt aynı (durağan+döngü) ·
13d shake döngüsü 10 kare (40+0+300+300=640 ms → round(9.6)), aralık 67, son kare = örnek · 13e 20 istek → Ready 2 kez, sonuncusu amplitude 20 ·
13f/f2 hata → Frames boş, Error dolu, iş parçacığı yaşıyor · 13g Dispose 0 ms · 13h hepsi "ThumbnailRender" iş parçacığında ·
13j 3 kart/arama/küçük resim · 13k hover → IsAnimating, kare ilerliyor, çıkınca durur · 13l tek/çift tık, Enter, ←, silme iptali · 13m 10 hızlı değişiklik → 1 istek.

### Tahmin yürüttüğüm / belirsiz noktalar
- Testler için `PresetManagerForm`'a public `RunEditDialog` (diyalog kancası) ve `Cards`, `PresetEditForm`'a `PreviewFrameIndex`, `PresetCard`'a `SimulateClick/SimulateDoubleClick` ekledim (prompt yalnız Confirm kancasından söz ediyordu).
- Hata kartı: küçük resim yerine hata metninin ilk cümlesi, tamamı tooltip'te. Hata kartı testi için sandbox, kullanıcıya SQL ile bozuk SkSL'li bir efekt satırı ekliyor (Cleanup siliyor).
- ThumbnailRenderer efekt bilinmiyorsa kendi "bilinmeyen efekt ..." metnini üretir (EditorSession'ın "bulunamadı" metni testin beklediği "bilinmeyen" kelimesini içermiyordu).
- Önbellek anahtarı: presetId|efektId|json uzunluğu|json.GetHashCode (süreç içi; kalıcı değil). Döngü baytları form önbelleğinde (LRU 8); kart Bitmap'leri yalnız fare üstündeyken kurar, çıkınca bırakır (bellek iki kat tutulmasın).
- Engine'de Renderer/PreviewPlayer/EditorSession'a dokunmadım; eksik bir şey çıkmadı.
- Kaydırıcı sürüklenirken "tek istek" 200 ms debounce'tan geliyor; çizici tarafındaki "son kazanır" ek güvence.

### git status --short (bu görevin dosyaları; diğerleri G12/başmühendis)
```
 M MyProject.UI/Presets/PresetEditForm.cs
 M MyProject.UI/Presets/PresetManagerForm.cs
 M MyProject.UI/UiTheme.cs            (G12 de ekledi; ikisi çakışmadı)
 M tools/PresetUiSandbox/PresetUiSandbox.csproj
 M tools/PresetUiSandbox/Program.cs
?? MyProject.Engine/Render/SampleFrame.cs
?? MyProject.Engine/Render/ThumbnailRenderer.cs
?? MyProject.UI/Presets/PresetCard.cs
?? MyProject.UI/Presets/ThumbBitmap.cs
```

### Ne öğrendik?
Küçük resimleri ayrı bir render iş parçacığında çizmemizin nedeni, Skia nesnelerinin ve derlenmiş shader'ların tek bir iş parçacığına ait olması: arayüz iş parçacığını çizimle meşgul etmeyiz, kartlar akıcı kalır ve editörün önizleme iş parçacığıyla hiçbir şey paylaşılmadığı için kilit/çökme riski olmaz. "Son istek kazanır" kuyruğu, kaydırıcı sürüklenirken yüzlerce eski isteğin boşuna çizilmesini önler: aynı anahtarlı bekleyen istek yenisiyle değişir, yalnız en güncel değer çizilir. Küçük resmi zarfın tepe anında (attackMs) alırız, çünkü zarf orada 1'dir — efekt en güçlü hâlindedir ve kart efekti en iyi orada anlatır; sıfır anında hiçbir şey görünmezdi. fps'i "1000/1" yapınca kare dizini doğrudan milisaniyeye eşit olur: "tepe anı 40. ms" demek "40. kare" demektir, kesirli fps yuvarlaması ya da kayma karışmaz ve aynı istek bayt bayt aynı kareyi verir.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- BM koşusu (G12 ile aynı, strict): check.ps1 çıkış 0, 11 sandbox; PresetUiSandbox GEÇTİ, 13i 16 durağan küçük resim 233 ms (< 1500).
- Kod: ThumbnailRenderer PreviewPlayer kalıbında (kendi iş parçacığı, Renderer orada kurulur ve bırakılır, dinleyici istisnası yutulur,
  (Key, Loop) başına son istek kazanır, fps 1000/1 → kare = ms); iç tamponlar yeniden kullanılıyor, sonuç kareleri istek başına bir kez.
  SampleFrame promptla birebir (G12 dokunmadı); UiTheme eklemeleri çakışmadı.
- PNG'ler: preset_cards (7 kart, seçili mavi, hata kartı kırmızı metin, uzun ad "…", küçük resimler 160x90 ezilmemiş), preset_edit_preview (320x180 dolu).
- Notlar: shake'in durağanı tepe anında neredeyse örnek kare gibi (kayma zamana bağlı; hareket fareyle görünür — kabul). Düzenleme penceresinde
  önizlemenin altı boş (görsel tasarım aşaması). Sandbox hata kartı için DB'ye bozuk efekt satırı ekliyor ve temizliyor.
- Elle (sağlamlaştırma günü): 30+ presetle fareyle gezinme akıcı mı, GDI nesne sayısı aç-kapa sonrası sabit mi.
- Sonra: editör kütüphane panelindeki kartlara aynı küçük resimler (ThumbnailRenderer hazır) — G15 ya da M2.
