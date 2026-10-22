# G07 · Editörde parametre paneli + öğe ayarları + preset uygula/kaydet

| Alan | Değer |
|---|---|
| Dalga | 4 |
| Bağımlılık | G16 ✅, G08 ✅, G03 ✅ (commit c965246) |
| Boyut | orta-büyük |
| Durum | ✅ |

> M1 akışının "kaydırıcıyla canlı önizleme → preset olarak kaydet" kısmı. G09 (paket ekranı) ile aynı anda yürür.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku — özellikle "Arayüz (WinForms) kuralları". Bu promptla çelişirse bu prompt geçerlidir.
- Değiştireceğin/üstüne kuracağın kod: C:\Proje\MyProject.UI\Editor\ (EditorForm.cs, EffectListView.cs), C:\Proje\tools\EditorUiSandbox\Program.cs.
- Kullanacağın hazır kod (oku, DEĞİŞTİRME): MyProject.UI\Presets\ParamPanel.cs (Bind/GetValues/ValuesChanged/ResetToDefaults/GetNumeric),
  MyProject.UI\UiTheme.cs, MyProject.Engine\EditorSession.cs + Commands\CommandRegistry.cs (setParam, setItem, addEffect argümanları —
  ya da `tools\vfxcli\bin\Debug\net48\vfxcli.exe commands` çıktısı), MyProject.Engine\ProjectDocument.cs (EffectItem),
  MyProject.BLL\EffectPresetService.cs + EffectLibraryService.cs (GetPresets, SavePreset, GetEffects), MyProject.Entities\EffectPreset.cs.
- Aynı anda G09 worker'ı çalışıyor: MyProject.UI\Packs\, tools\PackUiSandbox, UserMainForm/AdminMainForm'a bir satır, sln. Onlara dokunma.
  Derleme ya da check.ps1 onun yarım işi yüzünden kalırsa raporda belirt. Sen sln'ye proje EKLEMİYORSUN.

## Görev
Editörün sağ panelindeki "Parametreler (yakında)" sekmesini çalışır yap: efekt listesinde seçili öğenin parametreleri, zarfı ve ortak
ayarları burada düzenlenir; kaydırıcı sürüklenirken önizleme CANLI değişir. Ayrıca kütüphaneyle köprü: bir preseti oynatma kafasına
uygulamak ve seçili öğeyi preset olarak kaydetmek. İş mantığı formda YOK: her değişiklik bir EditorSession komutu (setParam / setItem /
addEffect); DB işleri BLL üzerinden küçük bir köprü sınıfında. Görsel güzellik hedef değil; renk/yazı tipi/boşluk YALNIZ UiTheme'den.

## 1) EffectListView'a seçim olayı (küçük ekleme)
- public string SelectedItemId { get; }  ·  public event EventHandler SelectedItemChanged
- RefreshList belge değişince listeyi yeniden kurarken SEÇİMİ KİMLİKLE KORUR (fx_2 seçiliyse yenilemeden sonra yine fx_2; silindiyse seçim yok).
  Yenileme sırasında SelectedItemChanged yalnız seçili kimlik gerçekten değiştiyse tetiklenir.
- Yeni eklenen öğe (Ekle düğmesi ya da preset uygulama) otomatik seçilir.

## 2) MyProject.UI\Editor\ItemInspector.cs : UserControl ("Parametreler" sekmesinin içeriği; sekme adı "Parametreler")
Üstte seçili öğenin başlığı ("fx_2 · Flaş"), sonra ORTAK AYARLAR satırları, sonra ParamPanel (efekt parametreleri + zarf).
- Ortak ayarlar: Başlangıç (ms, NumericUpDown 0..media süresi), Şiddet (intensity 0..4, adım 0.05), Karışım (mix 0..1, adım 0.05),
  Tohum (seed 1..16777215) + "Yeni tohum" düğmesi, Etiket (TextBox). Her değişiklik → setItem {id, <alan>}.
- ParamPanel.ValuesChanged → ÖNCEKİ değerlerle karşılaştır: değişen her parametre için setParam {id, name, value}; zarf değiştiyse
  setItem {id, envelope:{...}}. Değişmeyenler için komut GÖNDERME (her tikte tek komut; EditorSession art arda aynı alanı ≤ 1 sn içinde
  tek geri alma adımında birleştirir → 20 tiklik bir sürükleme = 1 Geri Al).
- GERİ BESLEME DÖNGÜSÜ YASAK: kendi gönderdiğin komutun Session.Changed'i paneli yeniden Bind ETMEMELİ (sürüklenen kaydırıcı zıplar).
  Yeniden Bind yalnız: seçili öğe değişince, Geri Al/Yinele'den sonra, ya da öğe başka yoldan değişince (değerler panelinkinden farklıysa).
- Seçim yokken: "Bir efekt seçin" etiketi; öğenin efekti kaynakta yoksa (silinmiş kullanıcı efekti) uyarı + panel salt okunur.
- Komut sonucu Ok değilse: EffectListView.ErrorText ile durum çubuğuna (EditorForm.ShowStatus yolu) yaz; panel belgedeki değere döner.
- Alt kısımda iki düğme: "Preset olarak kaydet…" ve "Varsayılanlara dön" (Varsayılanlara dön = parametreleri efektin varsayılanlarına çeken
  TEK bir Batch komutu → tek Geri Al).

## 3) Kütüphane köprüsü: MyProject.UI\Editor\EditorLibraryBridge.cs (form değil; BLL çağrıları burada)
- public interface IEditorLibrary { IList<PresetChoice> GetPresets(); DataResult<EffectPreset> SaveItemAsPreset(EffectItem item, string name); }
  PresetChoice { int PresetId; string Name; string EffectRef ("shake" ya da "user/<code>"); JObject Params; JObject Envelope }.
- BllEditorLibrary : IEditorLibrary — EffectPresetService/EffectLibraryService ile. EffectRef → EffectDefinitionId eşlemesi: yerleşikse Code,
  "user/<code>" ise kullanıcının efekti (GetEffects içinde UserId != null ve Code eşleşen). Bulunamazsa anlaşılır Türkçe hata.
- Kaydederken ParamValuesJson = {"schemaVersion":1,"params":item.Params,"envelope":{...}}; intensity/mix/seed/startMs presete GİRMEZ
  (preset = efekt + parametre + zarf; şiddet/karışım paket öğesinin alanı). Bunu UI'da tooltip ile belirt.
- EditorForm iki kurucu: EditorForm() → BllEditorLibrary; EditorForm(IEffectSource, IEditorLibrary library = null) → null ise preset
  özellikleri gizli (DB'siz sandbox testi bozulmasın).

## 4) "Efektler" sekmesine preset uygulama
- Efekt seçicinin altına ikinci satır: "Preset:" ComboBox (IEditorLibrary.GetPresets; "Ad · efekt") + "Uygula" → addEffect
  {effect: EffectRef, startMs: oynatma kafası, params, envelope, label: preset adı}. Liste, form açılışında ve "Preset olarak kaydet"ten sonra yenilenir.
- "Preset olarak kaydet…": basit ad sorusu (InputBox yerine küçük kodla kurulmuş diyalog; UiTheme), varsayılan ad = öğenin etiketi ya da
  efekt adı. Sonuç Message'ı durum çubuğunda (başarı/uyarı/hata).

## 5) tools\EditorUiSandbox'a yeni kontroller (mevcut 1–14 GEÇMEYE DEVAM etmeli)
DB'siz kısım (EditorForm(IEffectSource, sahte IEditorLibrary)):
 15. Liste: fx_1 shake, fx_2 flash; fx_2 seç → ItemInspector başlığı "fx_2", ParamPanel 2 satır (strength + color).
 16. ParamPanel strength NumericUpDown'ını programla 20 kez (0.50→0.70, ~50 ms arayla) değiştir → belgede strength 0.70; TEK Geri Al →
     eski değer (0.85); sürükleme boyunca panel yeniden Bind edilmedi (bir sayaçla ya da GetNumeric referansının değişmediğiyle göster).
 17. Önizleme canlı: strength 0.2 ile 0.9 arasında kare 31 → Player karesinin ortalama parlaklığı en az +40 farklı.
 18. Ortak ayarlar: Başlangıç 1500 → setItem; liste satırı "1.500–1.783 sn"; Karışım 0 → önizleme karesi efektsizle (aynı kare, efektler
     kapalı) ortalama mutlak fark < 1.
 19. Seçim korunur: fx_2 seçiliyken Geri Al/Yinele → hâlâ fx_2 ve panel değerleri belgedekiyle aynı.
 20. "Varsayılanlara dön" → tek komut, tek Geri Al.
 21. Sahte kütüphane: GetPresets 1 preset (wave, amplitude 30) döner → Uygula → yeni öğe startMs = oynatma kafası, amplitude 30, otomatik seçili.
DB'li kısım (gerçek BllEditorLibrary; test kullanıcısı "editorui.sandbox@example.com", IsActive = 0, LibrarySandbox'taki EnsureUser kalıbı;
başta ve sonda YALNIZ bu kullanıcının EffectPresets/PackItems/Packs/EffectDefinitions verisini parametreli SQL ile sil; CurrentSession.Start/Clear):
 22. fx_1 (shake, amplitude 33) → SaveItemAsPreset("Editörden Shake") → DB'de preset, ParamValuesJson amplitude 33, intensity alanı YOK.
 23. Aynı adla ikinci kayıt → başarısız, mesaj "zaten var".
 24. GetPresets kaydedileni döner → Uygula → yeni öğe amplitude 33.
- PNG: "Parametreler" sekmesi açıkken editor_params.png (ekran dışı, DrawToBitmap). Yolunu bas.

## DOKUNMA
- MyProject.UI\Presets\ (ParamPanel dahil — eksik bulursan raporda yaz), MyProject.UI\Packs\ (G09), UiTheme.cs, MainMenuExtras.cs,
  hocanın formları, MyProject.UI.csproj (gerekmez; gerekirse raporda gerekçe yaz).
- Engine, Effects, Video, BLL, DAL — eksik bir komut/servis bulursan raporda yaz, ekleme.
- _PLANLAMA\ içinde yalnız bu görev dosyasının "WORKER RAPORU" bölümü. git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0; EditorUiSandbox 1–24 GEÇTİ, ikinci çalıştırmada da (DB temizliği doğru)
- [ ] editor_params.png yazıldı; yolu raporda
- [ ] grep: Editor\ altında SQL yok, DAL kullanımı yok (yalnız BLL, EditorLibraryBridge.cs'te); Color.FromArgb / new Font( yok

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, EditorUiSandbox 15–24 çıktısı, PNG yolu,
`git status --short`, tahminlerin, ve öğrenciye "Ne öğrendik?" (3–6 cümle: geri besleme döngüsü neden olur ve nasıl önlenir; sürüklemenin neden
tek geri alma adımı olduğu; preset neden şiddet/karışım içermiyor).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Geri besleme döngüsü ve birleştirme (K-026) gerçekten çalışıyor mu — kendim editörü açıp kaydırıcıyı sürükleyerek de denemek isterim
  (öğrenciye "nasıl denerim" listesine ekle).
- G08 notu: ParamPanel.Bind geçersiz değerde sessizce varsayılana dönüyor → G07'de uyarı gösteriliyor mu.
- G10 (zaman çizgisi) ve G11 (dışa aktarma ekranı) bunun ardından; G10, G09'un paketlerini editöre yerleştirecek.

---

## WORKER RAPORU
**Değişen/eklenen dosyalar**
- Yeni: `MyProject.UI\Editor\ItemInspector.cs`, `MyProject.UI\Editor\EditorLibraryBridge.cs` (IEditorLibrary, PresetChoice, BllEditorLibrary).
- Değişen: `EffectListView.cs` (SelectedItemId/SelectedItemChanged, kimlikle seçim koruma, yeni öğe otomatik seçim, "Preset:" satırı + Uygula, SelectById, ReloadPresets), `EditorForm.cs` (iki kurucu, "Parametreler" sekmesi = ItemInspector, Inspector/Tabs özellikleri), `tools\EditorUiSandbox\Program.cs` (kontrol 15–24 + PNG), `tools\EditorUiSandbox\EditorUiSandbox.csproj` (BLL/DAL/Entities/Helpers referansı — DB'li test için).

**Bitti sayılır**
- ❌/⚠ check.ps1 çıkış 1: kalanlar EditorUiSandbox, EffectsSandbox, RenderSandbox — üçü de YALNIZ süre sınırı (ms/kare) yüzünden; makine G09 worker'ıyla aynı anda yüklüydü (örn. EditorUiSandbox kontrol 6: 72 ms > 33; EffectsSandbox 1080p 150–340 ms > 100; RenderSandbox 445 > 150). Mantık kontrolleri hepsi GEÇTİ. EditorUiSandbox: 74 geçti, tek KALDI kontrol 6 (eski, performans). Yük bitince yeniden çalıştırılmalı. Derleme: G09 PackUiSandbox kilidi bir kez derlemeyi engelledi, sonra düzeldi.
- ✅ EditorUiSandbox 15–24 GEÇTİ; DB'li kısım iki ayrı çalıştırmada da geçti (başta/sonda yalnız test kullanıcısının verisi siliniyor).
- ✅ editor_params.png: `C:\Users\Gly\AppData\Local\Temp\EditorUiSandbox\editor_params.png`
- ✅ grep: Editor\ altında SQL/DAL/Color.FromArgb/new Font( yok (BLL yalnız EditorLibraryBridge.cs'te).

**EditorUiSandbox 15–24 çıktısı (özet)**
15 başlık "fx_2 · Flaş", 1 float + 1 renk satırı · 16 21 değişim → strength 0.70, panel sayacı 1→1 (aynı NumericUpDown), TEK Geri Al → 0.85 · 17 parlaklık 151→241 (+90) · 18 startMs 1500, satır "1.500–1.783 sn", mix 0 → efektsizle fark 0 · 19 Geri Al/Yinele'de fx_2 seçili, kutular belgeyle aynı · 20 Varsayılanlara dön: sürüm +1, tek Geri Al ile geri · 21 wave startMs=1033, amplitude 30, zarf presetten, otomatik seçili · 22 ParamValuesJson amplitude 33, intensity/mix/seed/startMs yok · 23 "zaten var" · 24 uygulanan öğe amplitude 33; ayrıca arayüzden "Preset olarak kaydet" akışı ve liste yenileme (2 preset).

**git status --short** (benim dosyalarım): `M EditorForm.cs, M EffectListView.cs, ?? ItemInspector.cs, ?? EditorLibraryBridge.cs, M tools/EditorUiSandbox/{Program.cs,.csproj}`, ayrıca bu rapor; diğerleri G09/başmühendis.

**Tahminlerim / notlar**
- Geri besleme koruması: komut sırasında `_executing` bayrağı; Changed yok sayılır. Başka yoldan değişimde (Geri Al vb.) panel yalnız değerler farklıysa yeniden kurulur.
- Hata durumunda panel BeginInvoke ile belgedeki değere döner (olay işleyicisi içinde Bind etmemek için).
- Etiket kutusu Enter/odak kaybında gönderilir (her tuş vuruşunda değil).
- Efekti kaynakta olmayan öğede panel gizlenir + uyarı (G08 notu: ParamPanel.Bind geçersiz değerde sessizce varsayılana dönüyor; burada belge değerleri zaten doğrulanmış geldiğinden sorun çıkmadı, ama Bind uyarı vermiyor).
- Eksik/öneri: Engine'de "varsayılana dön" komutu yok; Batch ile çözüldü. Ad diyaloğu (AskNameDialog) elle denenmedi (sandbox'ta AskName sahte).
- Elle deneme (başmühendis): kaydırıcıyı sürükle → tek Ctrl+Z; Parametreler sekmesinden "Preset olarak kaydet…" → Efektler sekmesinde Preset listesi.

**Ne öğrendik?**
Geri besleme döngüsü: kaydırıcı komut gönderir, komut belgeyi değiştirir, belge değişince panel "yeni değer geldi" diye kendini yeniden kurar, kaydırıcı elimizden kayar. Önlemi: kendi gönderdiğimiz komutun değişim bildirimini yok saymak ve paneli yalnız gerçekten farklı bir değer geldiğinde (seçim, Geri Al, dış değişiklik) yeniden kurmak. Sürükleme tek geri alma adımıdır çünkü motor, aynı öğenin aynı parametresine 1 sn içinde gelen art arda komutları tek adımda birleştirir. Preset şiddet/karışım içermez, çünkü preset "efekt + parametre + zarf"dır; şiddet ve karışım efektin o anki kullanımına (paket öğesine) aittir, aynı preset farklı yerlerde farklı şiddette kullanılabilsin diye.

### G07-b

- **Dar panel:** `ParamPanel.cs` (yalnız yerleşim): panel genişliği < `LabelWidth + 260` ise parametre iki satır (üstte etiket, altta TrackBar + sabit `ButtonWidth*3/4` sayı kutusu; renk satırı aynı mantıkta, zarf girişleri orta sütuna da yayılır). Geniş panelde tek satır düzeni aynen; `OnResize` eşik geçilince değerleri koruyarak yeniden kurar. `ItemInspector`: etiket sütunu küçüldü, kutular satırı doldurur.
- **Preset/Efekt etiketleri:** `EffectListView`'da "Efekt:" ve "Preset:" etiketleri eklendi.
- **Yeni kontroller:** EditorUiSandbox 25 (TrackBar en dar 216 ≥ 150, NumericUpDown en dar 76 ≥ 70, Etiket kutusu 193 ≥ 150); PresetUiSandbox 12 (TrackBar 362 ≥ 250, tek satır düzeni korundu).
- **Hız kapıları:** EditorUiSandbox 6, EffectsSandbox 14, RenderSandbox 15 → `VFX_PERF_STRICT=1` değilse UYARI (KALDI değil), ölçüm yine yazılıyor. CLAUDE.md "Test"e satır eklendi.
- **Sonuç:** `check.ps1` çıkış 0 (8 sandbox GEÇTİ). `VFX_PERF_STRICT=1` ile EditorUiSandbox tek başına: TÜM KONTROLLER GEÇTİ (78), kare süresi 11,18 ms. editor_params.png yeniden üretildi ve görsel olarak kontrol edildi (`C:\Users\Gly\AppData\Local\Temp\EditorUiSandbox\editor_params.png`). MyProject.UI.exe açık değildi. git commit atılmadı.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY (G07-b ile)**
- İlk tur: mantık doğru (21 tik → tek Geri Al, geri besleme koruması `_executing`, preset uygula/kaydet DB'li testte), ama dar sağ panelde
  kaydırıcı ~20 px'e sıkışmıştı → G07-b (aynı oturum, high): dar düzende iki satır (kaydırıcı 216 px), "Efekt:/Preset:" etiketleri,
  hız kapıları VFX_PERF_STRICT'e bağlandı (CLAUDE.md "Test").
- editor_params.png'ye baktım: Ortak ayarlar, Güç kaydırıcısı geniş, renk satırı, zarf; okunur.
- BM: check.ps1 (normal) çıkış 0, 8 sandbox. VFX_PERF_STRICT=1 ile render 450 ms/kare çıktı — render kodu 57fe6aa'dan beri DEĞİŞMEDİ;
  ilk teşhis "makine yavaş moda geçti" YANLIŞTI → gerçek neden Windows güç kısma (EcoQoS) arka plan sürecini kısıyor (ARASTIRMA B-006, RISKLER D8; düzeltme G19).
- Not (G10b): ItemInspector Mix 0 iken önizleme efektsiz — doğru; kullanıcıya "Karışım 0 = efekt kapalı" ipucu eklenebilir.
