# G12 · Shader editörü: Efektlerim (CRUD) + kod yaz/derle/dene/kaydet + editöre canlı yansıma

| Alan | Değer |
|---|---|
| Dalga | 5 |
| Bağımlılık | G19 ✅, G07 ✅, G10b ✅ |
| Boyut | büyük (effort high) |
| Durum | 📝 prompt hazır |

> M1 akışının son adımı: "kendi shader'ını yaz" (F-003, K-005, K-017). G14 ile AYNI ANDA çalışır; ortak dosyalar: `UiTheme.cs` (ikisi de yalnız EKLER)
> ve `MyProject.Engine\Render\SampleFrame.cs` (içerik iki promptta BİREBİR aynı). G14'ün dosyaları: `MyProject.UI\Presets\`, `ThumbnailRenderer.cs`, PresetUiSandbox.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi oku (kod kuralları, "Arayüz (WinForms) kuralları", tuzaklar, "Test"). Sonra C:\Proje\docs\EFEKT_YAZMA.md (efekt biçimi — kullanıcı
  bu biçimde yazacak) ve docs\VFXCLI.md. Bu promptla çelişirse bu prompt geçerlidir.
- Okuyacağın hazır kod: MyProject.Effects\EffectCompiler.cs (CompileResult.Errors: satır numaralı, prelude kaydırması yapılmış), EffectDescriptor.cs
  (Parse → DescriptorResult.Errors), BuiltInEffects.cs; MyProject.BLL\EffectLibraryService.cs (GetEffects, GetEffect, SaveUserEffect, GetEffectUsage,
  DeleteUserEffect — HAZIR, değiştirme); MyProject.Engine\IEffectSource.cs, Render\Renderer.cs, Render\EffectCache.cs (anahtar = kod + SkSL özeti →
  kod değişince yeniden derler), Render\RenderService.cs; MyProject.UI\Editor\EditorEffectSource.cs, EditorForm.cs, EditorLibraryBridge.cs,
  Library\LibraryPanel.cs, Presets\ParamPanel.cs (şemadan kaydırıcı paneli — yeniden kullan), UiTheme.cs, MainMenuExtras.cs, UserMainForm.cs,
  AdminMainForm.cs; tools\vfxcli\Program.cs; test kalıbı için tools\PresetUiSandbox\Program.cs (DB test kullanıcısı + temizlik + Application.Run).
- AYNI ANDA başka bir worker (G14 · preset kartları) çalışıyor. Onun dosyaları: MyProject.UI\Presets\ (ParamPanel'i yalnız KULLAN, değiştirme),
  MyProject.Engine\Render\ThumbnailRenderer.cs, tools\PresetUiSandbox. Bunlara DOKUNMA. Ortak iki dosya:
  * MyProject.UI\UiTheme.cs — yalnız YENİ üye EKLE, mevcut üyeyi değiştirme/silme; düzenlemeden HEMEN önce dosyayı yeniden oku (o da ekliyor olabilir).
  * MyProject.Engine\Render\SampleFrame.cs — içeriği aşağıda BİREBİR verildi. Dosya yoksa bu içerikle oluştur; varsa (G14 yazmış olabilir) içerik
    aynıysa DOKUNMA; farklıysa değiştirme, raporda yaz.
- check.ps1'i G14 de çalıştırabilir: aynı anda iki check.ps1 ortak %TEMP% klasörlerini silip sahte KALDI üretebilir. KALDI görürsen önce tek başına
  ilgili sandbox'ı yeniden çalıştır; raporda belirt.
- MyProject.UI.exe açıksa (öğrenci deniyor olabilir) KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Görev (neden)
Kullanıcı kendi efektini SkSL ile yazar: kod kutusu → Derle → satır numaralı hatalar → otomatik oluşan kaydırıcılar → örnek karede canlı önizleme →
"ne kadar ağır" uyarısı → Kaydet. Kaydedilen efekt (user/<code>) editör kütüphanesinde "Benim efektlerim" altında HEMEN görünür ve kullanılabilir.
Efektlerim ekranı hocaya gösterilecek ikinci bir CRUD'dur (liste, ara, yeni, düzenle, kopyala, sil). İş mantığı formda YOK: deneme/ölçüm Engine'de
(başsız, vfxcli'den de çağrılır — öğrencinin LLM'leri efekt yazınca aynı kontrolü komut satırından yapacak, K-016/K-020), kayıt/silme BLL'de.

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

## 2) Engine — MyProject.Engine\Render\EffectTrial.cs (deneme + ağırlık ölçümü; UI bilmez)
  public static EffectTrialResult Check(string sksl)
  - Sırayla: (a) EffectDescriptor.Parse → hatalar Kind="header" (satır bulunabiliyorsa Line, yoksa 0); (b) EffectCompiler.Compile → hatalar
    Kind="compile", Line = CompileError.Line (kullanıcının dosyasındaki satır); (c) derlendiyse AĞIRLIK ölçümü (aşağıda). Kendi Renderer/EffectChain'ini
    kurar ve aynı çağrı içinde bırakır (Skia nesnesi çağrıdan dışarı çıkmaz → hangi iş parçacığından çağrılırsa çağrılsın güvenli).
  - EffectTrialResult: bool Ok; List<EffectProblem> Problems {int Line; string Kind; string Message}; EffectDescriptor Descriptor (parse olduysa);
    double Ms64, Ms128, Estimated1080pMs, Estimated480pMs; string Weight ("hafif" | "orta" | "ağır" | "çok ağır"); string WeightText (Türkçe tek cümle).
  - Ağırlık ölçümü (CPU'da shader maliyeti piksel sayısıyla doğrusal büyür; küçük boyutta sabit ek yük baskındır, bu yüzden İKİ boyuttan eğim alınır):
      1) 64x64 örnek karede (SampleFrame) efekti zarfın tepe anında (uEnv = 1, parametreler varsayılan) 1 ısınma + 5 ölçüm; Ms64 = medyan.
         Ms64 > 250 ise DUR: Weight = "çok ağır", 128 ve önizleme ÇALIŞTIRILMAZ (1080p'de dakikalar sürebilir; editör donmasın).
      2) 128x128'de aynısı → Ms128.
      3) eğim = (Ms128 − Ms64) / (128·128 − 64·64);  Estimated1080pMs = Ms64 + eğim · (1920·1080 − 64·64);  Estimated480pMs aynı formülle 854·480.
         eğim ≤ 0 çıkarsa (ölçüm gürültüsü) eğim = Ms128 / (128·128) al.
      4) Eşikler (1080p, tek efekt): ≤ 40 ms "hafif"; ≤ 120 "orta"; > 120 "ağır". WeightText örneği:
         "Tahmini 1080p: 85 ms/kare (480p önizleme ≈ 17 ms). 10 sn'lik 30 fps klip ≈ 26 sn'de dışa aktarılır." (sayılar hesaptan; InvariantCulture değil
         Türkçe okunur biçim serbest ama ondalık ayırıcı tutarlı olsun).
  public static bool RenderPreview(EffectDescriptor d, JObject presetValues, long atMs, byte[] bgraOut, int width, int height, out string error)
  - SampleFrame üzerinde tek kare: presetValues = {"params":{...},"envelope":{...}} (null → varsayılanlar); efekt 0 ms'de başlar, atMs anındaki kare.
    Belirlenimli: tohum sabit 1234. Aynı çağrı içinde kur-çiz-bırak. Hata (derleme/parametre) → false + error (Türkçe, satır numaralı), istisna YOK.
  - Bu sınıflar kare boyutlu tamponları çağrı içinde bir kez ayırır (64/128/örnek boyut küçük); döngü içinde new byte[] YOK.

## 3) Engine — kullanıcı efektlerinin YENİDEN yüklenebilmesi (IEffectSource.cs, küçük ekleme)
  - UserEffectSource'a public void Replace(IEnumerable<EffectDescriptor> descriptors) ekle: yeni sözlük + kod listesi kurup TEK referans atamasıyla
    değiştir (volatile alan; değişmez anlık görüntü). Neden: önizleme iş parçacığı Resolve'u UI kaydederken çağırabilir; kilitsiz ve yarışsız olmalı.
    Mevcut kurucu ve davranış aynı kalır. CompositeEffectSource zaten Codes'u her çağrıda yeniden toplar.
  - EngineSandbox'a 1 kontrol: Replace sonrası Resolve yeni efekti verir, eskisi kalkar, Codes güncel.

## 4) vfxcli — yeni alt komut: vfxcli check-effect <dosya.sksl>
  - EffectTrial.Check sonucu stdout'a JSON: {"ok":true,"code":"...","name":"...","params":[{name,label,min,max,default,unit}],"estimate1080pMs":85.2,
    "estimate480pMs":17.0,"weight":"orta","weightText":"..."} ya da {"ok":false,"errors":[{"code":"COMPILE_ERROR"|"INVALID_EFFECT_FILE","line":12,
    "message":"...","hint":"docs\\EFEKT_YAZMA.md §9"}]}. Çıkış: 0 ok, 1 hatalı efekt, 2 kullanım hatası (dosya yok → "bunu mu demek istediniz" gerekmez,
    yol + "dosya bulunamadı"). Mevcut WriteErrors/JSON kalıbını kullan. docs\VFXCLI.md tablosuna ve "Kendi efektini denemek" bölümüne ekle (1 satır + örnek).

## 5) UI — Efektlerim ekranı: MyProject.UI\Effects\EffectManagerForm.cs
  - PresetManagerForm (Presets\PresetManagerForm.cs) ile aynı düzen ve kalıp (Ara kutusu 300 ms gecikmeli, DataGridView, durum satırı, boş metin,
    Confirm test kancası), sütunlar: Ad, Kod (user/<code>), Kategori, Güncellenme. Düğmeler: Yeni · Düzenle · Yerleşikten kopyala… · Sil · Yenile.
  - Liste = EffectLibraryService.GetEffects() içinden UserId == oturumdaki kullanıcı olanlar; arama ad/kod/kategori içinde, Türkçe büyük/küçük harf
    duyarsız (LibraryPanel'deki normalleştirme kalıbı).
  - Sil: GetEffectUsage → preset varsa onay metni preset adlarıyla ("'X' silinsin mi? Bağlı 2 preset de silinecek: A, B") → DeleteUserEffect(id, true/false).
  - Yerleşikten kopyala…: yerleşik efektlerden birini seçtiren küçük liste (ad + kod) → ShaderEditorForm yeni efekt olarak açılır; metin = yerleşiğin
    .sksl'i, yalnız üst bilgide "code" → "<kod>_kopya" (zaten varsa _kopya2…), "name" → "<ad> (kopya)". (Öğrenci yerleşik efekti değiştirerek öğrenir.)
  - Ana menü: UserMainForm ve AdminMainForm'a "Efektlerim" düğmesi — "Presetlerim" ile AYNI kalıp, tek satır (MainMenuExtras.AddButton).

## 6) UI — MyProject.UI\Effects\ShaderEditorForm.cs
  Düzen (1280x800'de hiçbir şey kesilmesin; renk/yazı tipi/boşluk YALNIZ UiTheme; sabit Color.FromArgb / new Font / sihirli piksel YOK):
  ┌ araç şeridi: Derle (F5) · Kaydet (Ctrl+S) · Kapat ·································· ağırlık etiketi ("orta · ~85 ms/kare 1080p") ┐
  │ SOL (geniş): kod kutusu — satır numaralı (sol kenar sütunu), UiTheme.MonoFont, Tab = 4 boşluk, sözcük kaydırma YOK │ SAĞ: önizleme 320x180 (örnek kare) │
  │                                                                                                                   │      zaman kaydırıcısı 0..süre ms     │
  │                                                                                                                   │      ParamPanel (şemadan kaydırıcılar)│
  ├ ALT: hata listesi (Satır · Tür · Mesaj); çift tık → kod kutusunda o satıra git ve satırı seç ─────────────────────────────────────────────────────┤
  └ durum satırı ┘
  - Yeni efekt şablonu (Yeni düğmesi): docs\EFEKT_YAZMA.md §2 "Tam örnek"in yapısı, code "benim_efektim" (varsa _2, _3…), name "Benim efektim",
    category "Genel", tek parametre (amplitude). Şablon metni bir sabit/gömülü kaynakta; docs'tan çalışma anında OKUMA.
  - Derle: metin → arka planda (Task.Run) EffectTrial.Check → UI iş parçacığında: hata listesi, ağırlık etiketi (hafif = UiTheme.Text, orta = Accent,
    ağır/çok ağır = Danger), ParamPanel efektin şemasıyla yeniden kurulur (önceki değerler aynı adlı parametrelerde korunur), önizleme çizilir.
    Yazmayı bıraktıktan 800 ms sonra otomatik Derle (zamanlayıcı). Bir deneme sürerken yeni istek gelirse yalnız EN SONUNCU sıraya alınır (en fazla 1 bekleyen).
  - Önizleme: kaydırıcı ya da zaman değişince RenderPreview (arka planda, aynı "en sonuncu kazanır" kuralı), sonuç Bitmap'e UI iş parçacığında kopyalanır.
    Varsayılan zaman = zarfın tepe anı (attackMs). Ağırlık "çok ağır" ise önizleme çizilmez, yerine metin: "Efekt çok ağır; önizleme kapalı".
  - Kaydet: EffectLibraryService.SaveUserEffect(id, metin). Hata metni gelirse durum satırı + hata listesine (BLL metni "Satır N: ..." içerir; satır
    numarasını ayrıştırıp listeye koy). Kaydetmeden önce Derle hatalıysa kaydetme, "Önce hataları düzeltin (N hata)". Başarıda başlık "<ad> — user/<code>",
    public event EventHandler<EffectSavedEventArgs> Saved (EffectRef = "user/<code>").
  - Kaydedilmemiş değişiklikle kapatırken onay (Confirm kancası, test edilebilir).
  - Test için public: string Code {get;set;} (kod metni), Task CompileNowAsync(), IList<EffectProblem> Problems, string WeightLabelText,
    bool PreviewHasImage, DataResult<EffectDefinition> SaveNow(), void GoToLine(int line) + int CaretLine.

## 7) UI — editöre bağlama (EditorEffectSource, EditorForm, LibraryPanel, EditorLibraryBridge)
  - EditorEffectSource: UserEffectSource örneğini saklasın; public static void ReloadUserEffects() (ya da örnek metodu) BLL'den yeniden okuyup
    UserEffectSource.Replace çağırsın.
  - LibraryPanel (Efektler sekmesi): üstte "+ Yeni efekt…" düğmesi; "Benim efektlerim" kartında sağ tık menüsü "Kodu düzenle…", yerleşik kartta
    "Kopyasını düzenle…". LibraryPanel DB bilmez: public event'ler NewEffectRequested, EditEffectRequested(effectRef), CopyEffectRequested(effectRef).
    Kütüphane yoksa (DB'siz kurucu) düğme ve menü gizli.
  - EditorForm bu olayları dinler → ShaderEditorForm açar (modeless, sahibi editör). Saved olayında: kullanıcı efektlerini yeniden yükle →
    _libraryPanel.Reload() → önizlemeyi yeniden hazırla (Player.SetDocument(Session.Snapshot())) → durum: "Efekt kaydedildi: user/<code>".
    Böylece belgede zaten kullanılan bir kullanıcı efektinin kodu değişirse önizleme yeni kodla çizilir (EffectCache SkSL özetine baktığı için yeniden derler).
  - Efekt satırını kodla bulmak (EffectDefinitionId) gerekiyorsa IEditorLibrary'e küçük bir üye ekle (BllEditorLibrary BLL ile uygular; sahte kütüphane
    EditorUiSandbox'ta güncellensin, derleme kırılmasın).

## 8) Testler
tools\ShaderUiSandbox — YENİ konsol (PresetUiSandbox kalıbı: argümansız, GEÇTİ/KALDI, sonda TÜM KONTROLLER GEÇTİ, çıkış 0/1, gerçek Application.Run
mesaj döngüsü, işlenmemiş istisnada pencere açmadan KALDI, çıktı %TEMP%\ShaderUiSandbox). PlatformTarget x64. MyProject.sln VE MyProject.slnx'e ekle
(`dotnet sln ... add`; eklemeden önce/sonra `dotnet sln list`). check.ps1 tools\*Sandbox'u kendisi bulur — doğrula.
  DB'siz (Engine):
  1. SampleFrame: 160x90 iki kez → bayt bayt aynı; (0,0) pikseli ≈ #1E3A6E (±3), zemin pikseli yeşil baskın.
  2. Check(shake.sksl yerleşik) → Ok, Problems boş, Weight ∈ {hafif, orta}, Ms64 > 0, Estimated1080pMs > Ms128 > 0.
  3. Satır hatası: şablonda main gövdesinin ilk satırının hemen ardına `float x = undefinedThing;` ekle (eklenen satırın numarası N, testte metinden
     hesaplanır) → Ok=false, Kind=compile, Line = N (prelude kaydırması doğru).
  4. Üst bilgi hatası (JSON'da "code" yok) → Kind=header, mesaj "code" sözcüğünü içerir.
  5. Ağır efekt: 400 yinelemeli sabit sınırlı döngü (for (int i = 0; i < 400; i++) içinde sin/cos birikimi) → Weight "ağır" ya da "çok ağır"; hafif bir
     efektin (invert) tahmininden ≥ 5 kat büyük. Tahmin doğrulaması: shake için Estimated1080pMs, aynı makinede gerçek 1080p tek efekt RenderFrame
     süresinin (5 ölçüm medyanı) 0.5–2 katı içinde (VFX_PERF_STRICT=1 değilse yalnız UYARI).
  6. RenderPreview(invert, tepe anı) → çıktı ≈ 255 − SampleFrame (ortalama mutlak fark < 3); iki çağrı bayt bayt aynı.
  7. vfxcli check-effect: geçerli dosya → çıkış 0 + JSON ok:true; hatalı dosya → çıkış 1 + errors[0].line doğru; olmayan dosya → çıkış 2.
  UI (DB'siz):
  8. ShaderEditorForm: şablon → CompileNowAsync → Problems boş, ParamPanel 1 parametre, PreviewHasImage. Kodu bozup (3. madde) → Problems[0].Line = N;
     GoToLine(N) → CaretLine = N.
  9. PNG: shader_editor.png (geçerli efekt, önizleme dolu, ağırlık etiketi görünür) ve shader_editor_error.png (hata listesi dolu). KENDİN BAK:
     kod kutusu satır numaraları okunuyor, önizleme 320x180 kesilmemiş, hiçbir metin kesik değil.
  DB'li (gerçek BLL; test kullanıcısı + sonda temizlik — PresetUiSandbox kalıbı; ikinci koşuda da geçmeli):
  10. ShaderEditorForm → SaveNow → EffectManagerForm listesinde görünür; aynı code ile ikinci yeni efekt → BLL hatası durum satırında.
  11. Yerleşikten kopyala (shake) → kod "shake_kopya", kaydedilir, kütüphanede "user/shake_kopya".
  12. EditorForm (gerçek BllEditorLibrary): ShaderEditorForm Saved → LibraryPanel "Benim efektlerim" grubunda yeni efekt; Session addEffect
      {effect:"user/<code>"} Ok. Kodu değiştirip yeniden kaydet → Renderer yeni kodu kullanıyor (RenderService.RenderFrameToPng iki kez, PNG'ler farklı).
  13. Sil: preset bağlı efekt → onay metni preset adını içerir; onayla → efekt ve preset gitti.
  - EditorUiSandbox ve diğer tüm sandbox'lar GEÇMEYE DEVAM etmeli (LibraryPanel/IEditorLibrary değişikliği sahte kütüphaneyi etkiler).

## DOKUNMA
- MyProject.BLL, DAL, Entities, Video, Effects (hepsi yalnız KULLANILIR). Engine'de yalnız: SampleFrame.cs (yeni), EffectTrial.cs (yeni), IEffectSource.cs
  (Replace eklemesi). TimelineView, Presets\, Packs\, Export\, hocanın formları (UserMainForm/AdminMainForm'da yalnız tek satır düğme), MyProject.UI.csproj
  (SDK tarzı: yeni .cs dosyaları kendiliğinden derlenir; csproj'a dokunma — gerekirse raporda yaz).
- G14'ün dosyaları (yukarıda). _PLANLAMA\ içinde yalnız bu dosyanın "WORKER RAPORU". git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (11 sandbox: eski 10 + ShaderUiSandbox)
- [ ] ShaderUiSandbox 1–13 GEÇTİ, ikinci koşuda da (DB temizliği)
- [ ] Madde 5: shake için tahmin / gerçek 1080p oranı raporda (sayılarla)
- [ ] shader_editor.png ve shader_editor_error.png yolları raporda; kendin baktın, gördüğünü 2 cümleyle yaz
- [ ] grep: MyProject.UI\Effects\ altında Color.FromArgb / new Font( / SqlCommand yok
- [ ] vfxcli check-effect çıktısından bir örnek (geçerli + hatalı) raporda

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, test çıktısı özeti, PNG yolları, ağırlık ölçüm
sayıları (Ms64, Ms128, tahmin, gerçek), `git status --short`, belirsiz kalıp tahmin yürüttüğün noktalar, ve öğrenciye "Ne öğrendik?" (3–6 cümle:
shader maliyetinin piksel sayısıyla doğrusal büyümesi ve iki boyuttan eğim almanın sabit ek yükü neden ayıkladığı; hata satırının prelude yüzünden
neden kaydırıldığı; kaydedilen efektin editöre kilitsiz "anlık görüntü değiştirme" ile nasıl yansıdığı).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- PNG'lere bak: kod kutusu satır numarası, hata listesi, ağırlık etiketi rengi, önizleme kesilmemiş.
- Ağırlık tahmini: boş makinede shake/vignette/blockglitch için tahmin vs RenderSandbox gerçek 1080p ölçümü (0.5–2×).
- Gerçek uygulamada elle: editör → "+ Yeni efekt…" → kaydet → kütüphanede görünüyor → zaman çizgisine sürükle → kodu değiştir → önizleme değişti.
- SampleFrame.cs G14 ile aynı mı (git diff tek içerik)? UiTheme.cs'de iki görevin eklemeleri çakışmadan duruyor mu?
- Kategori listesi tutarsız: EFEKT_YAZMA §3 (Darbe, Işık, Renk, Glitch, Bükme…) ≠ kütüphane grupları (Darbe, Renk, Bozulma, Doku, Çerçeve). G15'te ya da M2'de tek liste.

---

## WORKER RAPORU

**Sonuç:** prompttaki her madde yapıldı. `check.ps1` çıkış 0 (11 sandbox: eski 10 + ShaderUiSandbox). ShaderUiSandbox 31 kontrol GEÇTİ; DB'li kısım iki ayrı koşuda geçti (kendi koşum + check.ps1 içindeki koşu; her koşu başta ve sonda test kullanıcısının verisini siler). Commit atılmadı.

### Dosyalar
- **Yeni (Engine):** `MyProject.Engine\Render\EffectTrial.cs` (Check, RenderPreview, EffectProblem, EffectTrialResult). `SampleFrame.cs` G14 tarafından önceden yazılmıştı, içeriği promptla aynıydı → dokunmadım.
- **Değişen (Engine):** `IEffectSource.cs` — `UserEffectSource.Replace` (değişmez `Snapshot` + `volatile` tek referans atama; kilitsiz).
- **vfxcli:** `tools\vfxcli\Program.cs` (`check-effect`), `docs\VFXCLI.md` (tablo satırı + "Efekti yazarken kontrol et" bölümü, geçerli/hatalı örnek).
- **Yeni (UI, `MyProject.UI\Effects\`):** `ShaderEditorForm.cs`, `EffectManagerForm.cs`, `CodeEditorBox.cs` (RichTextBox + satır numarası sütunu, Tab = 4 boşluk), `EffectTemplates.cs` (şablon + yerleşik kopya metni; docs'tan okumaz).
- **Değişen (UI):** `UiTheme.cs` (yalnız EKLEDİM: ShaderPreviewWidth/Height, GutterWidth, ErrorListHeight, CodeTabSpaces, GutterBackground, GutterText; G14'ün bloğuna dokunmadım), `UserMainForm.cs` / `AdminMainForm.cs` (tek satır "Efektlerim"), `Editor\EditorEffectSource.cs` (UserEffectSource'ları zayıf başvuruyla tutar, `ReloadUserEffects()`), `Editor\EditorForm.cs` (olaylar, `OpenShaderEditor`, `EffectSource`, `LastShaderEditor`; `OnActivated`'da kullanıcı efektleri de yeniden okunur), `Editor\EditorLibraryBridge.cs` (`IEditorLibrary.FindEffect`), `Editor\Library\LibraryPanel.cs` (+ Yeni efekt… düğmesi, sağ tık menüsü, `NewEffectRequested/EditEffectRequested/CopyEffectRequested`, test kancaları).
- **Testler:** yeni `tools\ShaderUiSandbox\` (sln + slnx'e eklendi, `dotnet sln list` ile doğrulandı; vfxcli'ye ProjectReference verdim ki `vfxcli.exe` çıktı klasörüne kopyalansın), `tools\EditorUiSandbox\Program.cs` (sahte kütüphaneye `FindEffect`).
- `MyProject.UI.csproj`'a dokunmadım (yeni dosyalar kendiliğinden derlendi).

### Bitti sayılır
- [x] check.ps1 → çıkış 0, 11 sandbox
- [x] ShaderUiSandbox 1–13 GEÇTİ; ikinci koşuda da (DB temizliği)
- [x] Tahmin / gerçek 1080p (aşağıda sayılarla)
- [x] PNG'ler bakıldı (aşağıda)
- [x] grep `MyProject.UI\Effects\`: `Color.FromArgb` / `new Font(` / `SqlCommand` yok
- [x] vfxcli check-effect örnekleri (aşağıda)

### Ağırlık ölçümü (boş olmayan makinede: G14 de çalışıyordu)
| efekt | Ms64 | Ms128 | tahmin 1080p | gerçek 1080p | oran |
|---|---|---|---|---|---|
| shake | 0.0 (≈0.03) | 0.2 | 19.6 ms | 20.5 ms | **0.96** |
| vignette | – | – | 24.8 ms | 26.9 ms | **0.92** |
| blockglitch | – | – | 48.4 ms | 50.0 ms | **0.97** |
| 400 döngülü (test 5) | 6.6 | 26.6 | 3374 ms → "ağır" | – | invert tahmini 11.3 ms (≈300×) |

Hepsi 0.5–2× içinde (`VFX_PERF_STRICT` olmadan uyarı olurdu, şimdi gerekmedi). Şablon efekti: tahmin 15.2 ms "hafif".

### PNG'ler (kendim baktım)
- `C:\Users\Gly\AppData\Local\Temp\ShaderUiSandbox\shader_editor.png`, `...\shader_editor_error.png`, ayrıca `...\effect_manager.png`.
- Gördüğüm: 22 satırlık kod numaralı ve hizalı okunuyor, önizleme 320x180 kesilmeden dalgalı örnek kareyi gösteriyor, sağda zaman kaydırıcısı + "Genlik" kaydırıcısı + zarf alanları ve üstte "hafif · ~15 ms/kare 1080p" etiketi var; hiçbir metin kesik değil (yalnız çok uzun kod satırları sözcük kaydırma olmadığı için yatay kayıyor, istenen buydu). Hata PNG'sinde etiket kırmızı "hatalı · 1 hata", alt listede "20 · Derleme · unknown identifier 'undefinedThing'" ve durum satırında aynı hata görünüyor; hatalı derlemede son iyi önizleme ekranda kalıyor.

### vfxcli check-effect
Geçerli (çıkış 0): `{"ok":true,"code":"benim_efektim","name":"Benim efektim","params":[{"name":"amplitude","label":"Genlik (px)","min":0.0,"max":80.0,"default":20.0,"unit":"px"}],"estimate1080pMs":15.2,"estimate480pMs":3.0,"weight":"hafif","weightText":"Tahmini 1080p: 15 ms/kare (480p önizleme ≈ 3,0 ms). 10 sn'lik 30 fps klip ≈ 5 sn'de dışa aktarılır."}`
Hatalı (çıkış 1): `{"ok":false,"errors":[{"code":"COMPILE_ERROR","line":20,"message":"unknown identifier 'undefinedThing'","hint":"docs\\EFEKT_YAZMA.md §9"}]}`. Olmayan dosya: çıkış 2.

### `git status --short` (benim olmayanlar G14: Presets\*, ThumbnailRenderer.cs, PresetUiSandbox, SampleFrame.cs)
```
 M MyProject.Engine/IEffectSource.cs        ?? MyProject.Engine/Render/EffectTrial.cs
 M MyProject.UI/AdminMainForm.cs            ?? MyProject.UI/Effects/
 M MyProject.UI/Editor/EditorEffectSource.cs ?? tools/ShaderUiSandbox/
 M MyProject.UI/Editor/EditorForm.cs        (G14) ?? SampleFrame.cs, ThumbnailRenderer.cs, Presets/PresetCard.cs, ThumbBitmap.cs
 M MyProject.UI/Editor/EditorLibraryBridge.cs   (G14) M Presets/PresetEditForm.cs, PresetManagerForm.cs, tools/PresetUiSandbox/*
 M MyProject.UI/Editor/Library/LibraryPanel.cs
 M MyProject.UI/UiTheme.cs, UserMainForm.cs, MyProject.sln, MyProject.slnx, docs/VFXCLI.md
 M tools/EditorUiSandbox/Program.cs, tools/vfxcli/Program.cs
```

### Belirsiz kalıp tahmin yürüttüğüm noktalar
1. **ParamPanel etiketi çift birim:** ParamPanel `@unit px` olan parametrenin etiketine " (px)" ekliyor; şablondaki `@label "Genlik (px)"` (docs'taki yazım) ekranda "Genlik (px) (px)" çıkıyor (yerleşik shake'te de aynı). ParamPanel G14'ün alanı, dokunmadım; ya docs/şablon "birimsiz etiket" olmalı ya ParamPanel.
2. **Kayıtta hata satırı:** BLL mesajı "• Satır N: …" kalıbında; bunu `Satır` numarası ayrıştırarak listeye koydum, tür "Kayıt/Derleme/Üst bilgi".
3. **Zarf/değer koruma:** Derleme sonrası panel yeniden kurulurken aynı adlı+aynı türlü parametre değerleri korunuyor; zarf (attack/hold/decay/curve) yalnız üst bilgideki zarf değişmediyse korunuyor, değiştiyse yeni başlıktaki alınıyor ve zaman kaydırıcısı tepe anına (attackMs) gidiyor.
4. **Üst bilgi hata satırı:** `EffectDescriptor.Parse` hataları metin; "Satır N:" ile başlıyorsa Line dolduruldu, başlamıyorsa (ör. `code` eksik) Line = 0.
5. **Editör `OnActivated`:** Efektlerim'de silinen/düzenlenen efektler editöre yansısın diye (DB'li kurucuyla) kullanıcı efektleri her etkinleşmede yeniden okunuyor (kütüphane zaten her seferinde yenileniyordu).
6. Çok ağır efektte (`Ms64 > 250`) Estimated1080pMs, yalnız 64x64 ölçümünden kaba üst-ölçek (alt sınır) olarak dolduruluyor; Ms128 = 0.
7. check.ps1 sırasında "UYARI (yavaş): hueshift 50.27 ms/kare" çıktı (RenderSandbox/EffectsSandbox, KALDI sayılmaz; bu görevle ilgisiz, G14 paralel çalışıyordu). Ayrıca G14 ile eşzamanlı check çalıştırmadım (sahte KALDI görmedim).

### Ne öğrendik?
Bir shader her piksel için ayrı çalıştığından maliyeti piksel sayısıyla doğrusal büyür; ama 64x64 gibi küçük karede çizim kurulumu ve kopyalama gibi **sabit ek yük** baskındır ve ölçümü yanıltır (shake: 64'te ≈ 0.03 ms, 1080p'de ≈ 20 ms). Bu yüzden iki boyut ölçüp (64² ve 128²) eğimi alıyoruz: fark alınınca sabit yük birbirini götürür, geriye "piksel başına maliyet" kalır ve 1080p'ye `Ms64 + eğim·(1920·1080 − 64²)` ile uzatılır (testte gerçek ölçümle 0.92–0.97 oranında tuttu). Derleme hatasının satır numarası kaymasının nedeni, motorun her efektin başına yardımcı kütüphaneyi (prelude) eklemesidir: Skia hatayı birleşik metindeki satırla bildirir, derleyici prelude'ün satır sayısını çıkarıp hatayı kullanıcının dosyasındaki satıra çevirir. Kaydedilen efekt editöre kilit kullanmadan yansır: `UserEffectSource` içindeki sözlük+liste değişmez bir "anlık görüntü"dür; kayıt olunca yenisi yanda kurulup tek referans atamasıyla yerine geçer, önizleme iş parçacığı aynı anda okusa bile ya eski ya yeni listeyi bütün görür, ve `EffectCache` anahtarına SkSL özeti girdiği için kod değişince efekt otomatik yeniden derlenir.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- BM koşusu, boş makine, `VFX_PERF_STRICT=1`: check.ps1 çıkış 0, **11 sandbox**, 118 sn. ShaderUiSandbox GEÇTİ.
  Ağırlık tahmini / gerçek 1080p: shake 18,0/21,5 (0,84), vignette 25,4/26,9 (0,94), blockglitch 46,5/49,1 (0,95); 400 döngülü 3351 ms "ağır".
- Kod: `EffectTrial` her çağrıda Skia nesnesini kurar-bırakır (iş parçacığından bağımsız), istisna sızmaz; `UserEffectSource.Replace` değişmez
  Snapshot + volatile tek atama; EditorEffectSource zayıf başvurulu kaynak listesi; Saved → Reload + Player.SetDocument. vfxcli check-effect satırlı JSON.
- PNG'ler: shader_editor (satır numaraları, örnek karede dalga, "hafif · ~14 ms/kare 1080p"), shader_editor_error (kırmızı "hatalı · 1 hata",
  "20 · Derleme · unknown identifier"), effect_manager (liste düzgün). Kesik metin yok.
- Küçük notlar (G15 / sağlamlaştırma): (1) "Genlik (px) (px)": ParamPanel `@unit px` için etikete birim ekliyor, docs/şablon etiketi de içeriyor →
  tek yerde karar (ParamPanel, etikette birim varsa eklemesin). (2) EditorForm.OnActivated her etkinleşmede kullanıcı efektlerini DB'den okuyor ama
  Player.SetDocument çağırmıyor → Efektlerim'de değişen kod editör önizlemesine bir sonraki belge değişikliğinde yansır. (3) Kategori listesi
  tutarsızlığı (EFEKT_YAZMA §3 ≠ kütüphane grupları) duruyor.
- Elle (sağlamlaştırma günü): editör → "+ Yeni efekt…" → kaydet → kütüphane → zaman çizgisine sürükle → kodu değiştir → önizleme değişti.
