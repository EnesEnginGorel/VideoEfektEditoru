# G08 · Preset CRUD ekranı + yeniden kullanılabilir parametre paneli

| Alan | Değer |
|---|---|
| Dalga | 3 |
| Bağımlılık | G03 ✅ |
| Boyut | orta |
| Durum | ✅ |

> "Asla kesilmeyecek" CRUD ekranı (hocanın istediği). G16 ve G13 ile aynı anda yürür. Buradaki `ParamPanel` UserControl'ü
> G07'de editörün parametre paneli olarak yeniden kullanılacak.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku — özellikle "Arayüz (WinForms) kuralları". Bu promptla çelişirse bu prompt geçerlidir.
- Kullanacağın hazır kod (oku, DEĞİŞTİRME): C:\Proje\MyProject.BLL\EffectPresetService.cs, EffectLibraryService.cs (GetEffects, GetEffect),
  C:\Proje\MyProject.Entities\EffectPreset.cs, EffectDefinition.cs, C:\Proje\MyProject.Effects\EffectDescriptor.cs, EffectParam.cs,
  EnvelopeSpec.cs, PresetValues.cs (yalnız public üyeler). Kullanıcı bilgisi: MyProject.Helpers.CurrentSession (DEĞİŞTİRME).
  Örnek test kalıbı (DB test kullanıcısı, temizlik): C:\Proje\tools\LibrarySandbox\Program.cs ilk ~120 satır.
- Aynı anda iki worker daha çalışıyor: G16 (MyProject.UI\Editor\, MyProject.Engine\Preview\, tools\EditorUiSandbox, MyProject.UI.csproj)
  ve G13 (MyProject.Effects\BuiltIn, tools\EffectsSandbox). Onların dosyalarına dokunma. MyProject.UI.csproj'u DEĞİŞTİRME (yalnız G16
  değiştiriyor; formlarını Designer dosyası olmadan kodla kur — SDK projesi .cs'leri kendiliğinden derler). dotnet sln add yaparken
  önce/sonra `dotnet sln MyProject.sln list` çalıştır, başkalarının projelerini silme. Derleme ya da check.ps1 onların yarım işi yüzünden
  kalırsa raporda belirt.

## Görev
Kullanıcının kendi presetlerini (efekt + ayarlanmış parametreler + zarf, DB'de EffectPresets) listeleyip arayabileceği, ekleyip
düzenleyebileceği, silebileceği SADE AMA TAM ÇALIŞIR bir ekran. Görsel güzellik şimdi hedef değil; renk/yazı tipi/boşluk YALNIZ
UiTheme'den. İş mantığı formda YOK: doğrulama, sahiplik, normalleştirme, audit zaten EffectPresetService'te; form yalnız onu çağırır ve
sonucu (Success/Message) gösterir. Hareketli önizleme kartları SONRAKİ görev (G14) — bu görevde önizleme yok.

## Ortak arayüz dosyaları (G16 ve G08 aynı anda yazıyor — İÇERİK BİREBİR AYNI, değiştirme)
Önce dosya var mı bak. YOKSA aşağıdaki içerikle aynen oluştur. VARSA (öteki görev oluşturmuştur) DOKUNMA, olduğu gibi kullan.
Bu dalgada bu iki dosyaya üye EKLEME; eksik bir değer gerekirse mevcut olanların katlarını kullan ve raporda öner.

C:\Proje\MyProject.UI\UiTheme.cs
-----
using System.Drawing;
using System.Windows.Forms;

namespace MyProject.UI
{
    /// <summary>
    /// Yeni ekranların TEK görünüm kaynağı (K-028): renk, yazı tipi, boşluk. Formlarda sabit Color/Font/piksel yazılmaz;
    /// görsel tasarım aşamasında yalnız bu dosya değişir.
    /// </summary>
    internal static class UiTheme
    {
        // Renkler
        public static readonly Color Background = SystemColors.Control;
        public static readonly Color Surface = SystemColors.Window;
        public static readonly Color Text = SystemColors.ControlText;
        public static readonly Color MutedText = SystemColors.GrayText;
        public static readonly Color Accent = Color.FromArgb(0, 120, 215);
        public static readonly Color Danger = Color.FromArgb(196, 43, 28);
        public static readonly Color PreviewBackground = Color.Black;

        // Yazı tipleri
        public static readonly Font BodyFont = new Font("Segoe UI", 9f);
        public static readonly Font HeaderFont = new Font("Segoe UI", 11f, FontStyle.Bold);
        public static readonly Font MonoFont = new Font("Consolas", 9f);

        // Boşluklar ve boyutlar (piksel, 96 dpi)
        public const int Gap = 8;
        public const int SmallGap = 4;
        public const int ButtonHeight = 30;
        public const int ButtonWidth = 110;
        public const int RowHeight = 28;
        public const int LabelWidth = 140;
        public const int SidePanelWidth = 320;

        /// <summary>Formu temaya getirir; alt kontroller yazı tipini ve rengi miras alır.</summary>
        public static void Apply(Control root)
        {
            root.BackColor = Background;
            root.ForeColor = Text;
            root.Font = BodyFont;
        }
    }
}
-----

C:\Proje\MyProject.UI\MainMenuExtras.cs
-----
using System;
using System.Drawing;
using System.Windows.Forms;

namespace MyProject.UI
{
    /// <summary>
    /// Hocanın ana ekranlarına (UserMainForm, AdminMainForm) tasarım dosyalarına dokunmadan düğme ekler:
    /// mevcut kontrollerin altına, onlarla aynı genişlikte yeni bir satır açar ve formu uzatır.
    /// </summary>
    internal static class MainMenuExtras
    {
        public static Button AddButton(Form form, string text, EventHandler onClick)
        {
            int left = int.MaxValue, right = 0, bottom = 0;
            foreach (Control c in form.Controls)
            {
                left = Math.Min(left, c.Left);
                right = Math.Max(right, c.Right);
                bottom = Math.Max(bottom, c.Bottom);
            }
            if (left == int.MaxValue) { left = UiTheme.Gap; right = form.ClientSize.Width - UiTheme.Gap; }

            var button = new Button
            {
                Text = text,
                Font = UiTheme.BodyFont,
                Left = left,
                Top = bottom + UiTheme.Gap,
                Width = right - left,
                Height = UiTheme.ButtonHeight + UiTheme.Gap
            };
            button.Click += onClick;
            form.Controls.Add(button);
            form.ClientSize = new Size(form.ClientSize.Width, button.Bottom + UiTheme.Gap * 2);
            return button;
        }
    }
}
-----
Ana ekranlara bağlanma: UserMainForm.cs ve AdminMainForm.cs kurucusunun SONUNA (InitializeComponent ve mevcut satırlardan sonra)
YALNIZ bir satır ekle: MainMenuExtras.AddButton(this, "<düğme metni>", (s, e) => { ... formu aç ... });
Öteki görev de aynı kurucuya kendi satırını ekliyor: düzenlemeden HEMEN önce dosyayı yeniden oku, yalnız kendi satırını ekle,
onunkini silme/taşıma. Designer.cs dosyalarına ve bu iki formun başka hiçbir yerine dokunma.

## Yapılacaklar (MyProject.UI\Presets\ klasörü; sınıflar public)
1. ParamPanel : UserControl — YENİDEN KULLANILABİLİR (G07 editörde de kullanacak), DB ve BLL BİLMEZ.
   - void Bind(EffectDescriptor descriptor, JObject values)   // values: {"params":{...},"envelope":{...}} biçimi; null → varsayılanlar
   - JObject GetValues()   // aynı biçim: {"schemaVersion":1,"params":{ad: sayı | "#RRGGBB"},"envelope":{attackMs,holdMs,decayMs,curve}}
   - event EventHandler ValuesChanged   // her kullanıcı değişikliğinde (kaydırıcı sürüklerken de) — G07 canlı önizleme için
   - void ResetToDefaults()
   - Her float parametre bir satır: etiket (@label, yoksa ad; @unit varsa "(px)" eki) + TrackBar (min..max, 1000 adım) + NumericUpDown
     (ondalık 2–3 basamak, InvariantCulture DEĞİL — kullanıcı kültüründe gösterim serbest, ama JSON'a sayı olarak yazılır) ikisi senkron.
     Açıklama (@desc) ToolTip olarak. Renk parametresi: renk örneği + "Seç…" (ColorDialog) + "#RRGGBB" metin.
   - Zarf bölümü: attackMs, holdMs, decayMs (NumericUpDown, 0..60000, adım 10) + curve (ComboBox: exp, linear, smooth, bounce).
   - Satır yüksekliği UiTheme.RowHeight, etiket genişliği UiTheme.LabelWidth; parametre sayısı kadar satır, kaydırılabilir (AutoScroll).
2. PresetEditForm : Form (diyalog) — yeni ya da var olan preset:
   - Ad (TextBox), Efekt (ComboBox: EffectLibraryService.GetEffects(), "Ad (code)" gösterimi; düzenlemede efekt DEĞİŞTİRİLEMEZ — kilitli),
     altında ParamPanel. Efekt seçilince ParamPanel o efektin descriptor'ıyla yeniden kurulur (EffectDescriptor.Parse(SkslCode)).
   - "Varsayılanlara Dön", "Kaydet", "Vazgeç". Kaydet → EffectPresetService.SavePreset(preset{ParamValuesJson = ParamPanel.GetValues()});
     Success değilse Message'ı göster (diyalog açık kalır); Message'da uyarı varsa (sıkıştırılan değer vb.) bilgi olarak göster.
   - Diyaloğu kapatmadan test edilebilsin diye: public bool TrySave(out string message).
3. PresetManagerForm : Form — liste ekranı:
   - Üstte arama kutusu (yazdıkça 300 ms gecikmeyle GetPresets(search)), sağında "Yeni", "Düzenle", "Kopyala", "Sil", "Yenile".
   - DataGridView (salt okunur, tam satır seçimi): Ad, Efekt, Kod, Güncellenme (yoksa Oluşturulma) — tarih yerel kültürde.
     Çift tık = Düzenle. Boş liste: "Henüz presetiniz yok — 'Yeni' ile başlayın." etiketi.
   - Kopyala: seçili presetin değerleriyle yeni PresetEditForm, ad "<ad> (kopya)" (benzersizlik BLL'de; hata gelirse göster).
   - Sil: GetPresetUsage → kullanılmıyorsa onay ("'X' silinsin mi?") → DeletePreset(id, false). Paketlerde kullanılıyorsa onay metni
     paket adlarını listeler ("Şu paketlerden de çıkarılacak: A, B") → DeletePreset(id, true). Sonuç mesajı durum satırında.
   - Test için public üyeler: void ReloadList(string search = null); int RowCount { get; }; void SelectById(int presetId).
4. Ana ekranlara bağlanma (yukarıdaki kurala göre): MainMenuExtras.AddButton(this, "Presetlerim", (s, e) => new PresetManagerForm().Show());

## tools\PresetUiSandbox (YENİ konsol, net48 x64, argümansız; check.ps1 kendiliğinden bulur)
- ProjectReference: MyProject.UI, MyProject.BLL, MyProject.DAL, MyProject.Entities, MyProject.Helpers. [STAThread] Main.
- DB: test kullanıcısı "presetui.sandbox@example.com" (IsActive = 0, LibrarySandbox'taki EnsureUser kalıbı); başta ve sonda YALNIZ bu
  kullanıcının EffectPresets/PackItems/Packs verisini sil (parametreli SQL). CurrentSession.Start ile bu kullanıcı olarak çalış; sonda Clear.
- Kontroller (GEÇTİ/KALDI; sonda "TÜM KONTROLLER GEÇTİ"; çıkış 0/1):
  1. ParamPanel.Bind(shake descriptor, null) → 2 float satırı; GetValues: amplitude 12, frequency 14, zarf 40/0/300/exp (varsayılanlar).
  2. Bind(flash, {"params":{"color":"#FFE0A0"}}) → renk satırı var, GetValues color "#FFE0A0", strength 0.85.
  3. Satırın NumericUpDown'ını programla 30 yap → ValuesChanged tetiklendi, GetValues amplitude 30; ResetToDefaults → 12.
  4. Türkçe kültür: Thread.CurrentCulture = tr-TR iken GetValues JSON'unda "0.85" (virgül değil) ve geri Bind edince aynı değer.
  5. PresetEditForm (yeni, shake, ad "UI Sert Shake", amplitude 40) → TrySave true; DB'de preset var, ParamValuesJson amplitude 40.
  6. Aynı adla ikinci kayıt → TrySave false, mesaj "zaten var" içeriyor.
  7. Düzenleme: preseti aç → efekt ComboBox'ı Enabled=false; amplitude 50 yap, kaydet → DB'de 50.
  8. PresetManagerForm: ReloadList → RowCount = kullanıcının preset sayısı; ReloadList("sert") → 1; ReloadList("%") → 0 (LIKE kaçışı).
  9. Sil (kullanılmayan) → DB'den gitti. Pakette kullanılan preset (PackService ile paket kur) → silme onay metni paket adını içeriyor
     (onay metnini üreten kod test edilebilir bir metot olsun); DeletePreset(true) → preset ve paket öğesi gitti, paket duruyor.
  10. Ekran dışı PNG (RISKLER G5): PresetManagerForm (3 presetle) ve PresetEditForm (flash, renk satırlı) DrawToBitmap →
      %TEMP%\PresetUiSandbox\preset_list.png, preset_edit.png. Kontrol: form boyutunda, boş değil (std sapma > 5). Yollarını bas.
  11. Başka kullanıcının preseti (DB'ye doğrudan ikinci test kullanıcısı adına ekle: "presetui.sandbox.b@example.com") listede görünmez.

## DOKUNMA
- BLL, DAL, Entities, Effects, Engine, Video, Database — eksik bir servis metodu bulursan raporda yaz, ekleme.
- MyProject.UI.csproj; hocanın formları (yalnız UserMainForm.cs ve AdminMainForm.cs kurucusuna TEK satır); G16'nın Editor\ klasörü.
- _PLANLAMA\ içinde yalnız bu görev dosyasının "WORKER RAPORU" bölümü. git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (PresetUiSandbox dahil); PresetUiSandbox 1–11 GEÇTİ, ikinci çalıştırmada da GEÇTİ (temizlik doğru)
- [ ] preset_list.png ve preset_edit.png yazıldı; yolları raporda
- [ ] grep: Presets\ altında Color.FromArgb / new Font( / sabit piksel konum-boyut yok (UiTheme dışı); SQL yok (UI DAL'a erişmiyor)
- [ ] UserMainForm/AdminMainForm'da "Presetlerim" düğmesi

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, PresetUiSandbox çıktısı, PNG yolları,
`git status --short`, tahminlerin, ve öğrenciye "Ne öğrendik?" (3–6 cümle: parametre panelinin neden şemadan otomatik kurulduğu; form
neden doğrulama yapmıyor; Türkçe kültürde sayı biçimi).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- preset_list.png / preset_edit.png'ye bak (etiket-kutu binmesi, kesik metin). Gerçek oturumla (Login → Presetlerim) bir kez dene.
- ParamPanel API'si G07'nin girdisi: ValuesChanged sıklığı (sürüklemede her tik) → G07'de setParam birleştirmesi (K-026) ile uyumlu mu.
- UserMainForm/AdminMainForm'da G16 ile iki satır çakışması olmadı mı (git diff).

---

## WORKER RAPORU
**Eklenen dosyalar:** `MyProject.UI\Presets\ParamPanel.cs`, `PresetEditForm.cs`, `PresetManagerForm.cs`; `tools\PresetUiSandbox\{PresetUiSandbox.csproj,Program.cs}` (hem .sln hem .slnx'e eklendi; ekleme öncesi/sonrası liste 14 → 15, başkasının projesi silinmedi).
`MyProject.UI\UiTheme.cs` ve `MainMenuExtras.cs` görev metnindeki içerikle BİREBİR oluşturuldu (ikisi de yoktu; G16'dan önce ben yazdım).
**Değişen:** `UserMainForm.cs` ve `AdminMainForm.cs` kurucusuna tek satır `MainMenuExtras.AddButton(this, "Presetlerim", ...)` (G16'nın "Video Editörü" satırı da şu an orada, birbirini bozmadı). MyProject.UI.csproj'a dokunmadım (Effects/Newtonsoft'a BLL üzerinden geçişli erişiliyor, derleniyor).

**Bitti sayılır:**
- ✅ PresetUiSandbox 13 kontrol (görevdeki 1–11, 9 ve 10 ikişer alt kontrol) GEÇTİ; check.ps1 içinde de, ayrıca tek başına ikinci çalıştırmada da GEÇTİ (temizlik doğru).
- ❌ check.ps1 çıkış 1: yalnız **EffectsSandbox** KALDI — `hueshift 1080p 52.49 ms/kare (≤ 50)` ve `blockglitch 53.21 ms/kare (≤ 50)` performans eşikleri (G13 yeni efektleri + aynı anda çalışan diğer görevlerin yükü). Benim değişikliğimle ilgisi yok; EngineSandbox, LibrarySandbox, RenderSandbox, VideoSandbox ve PresetUiSandbox GEÇTİ. Derleme temiz.
- ✅ PNG'ler: `C:\Users\Gly\AppData\Local\Temp\PresetUiSandbox\preset_list.png` (976x679), `...\preset_edit.png` (656x679). Gözle baktım: etiket/kutu binmesi yok, metin kesilmiyor.
- ✅ grep: Presets\ altında `Color.FromArgb`, `new Font(`, sabit piksel konum/boyut, SQL yok.
- ✅ Her iki ana formda "Presetlerim" düğmesi.

**PresetUiSandbox çıktısı (özet):** 1, 2, 3, 4, 5, 6, 7, 8, 9a, 9b, 10a, 10b, 11 hepsi GEÇTİ → `TÜM KONTROLLER GEÇTİ (13)`.

**Tahminler / kararlar (başmühendis bilsin):**
- `ParamPanel`: ek public yardımcılar `FloatRowCount`, `ColorRowCount`, `GetNumeric(paramName)` (test için). `ResetToDefaults`/`Bind` satırları yeniden kurar → önceden alınmış NumericUpDown referansları geçersizleşir (G07'de `GetNumeric`'i her seferinde yeniden al). `ValuesChanged` sürüklemede HER tikte tetiklenir (kaydırıcı + sayı kutusu senkron; Bind sırasında tetiklenmez, ResetToDefaults sonunda bir kez tetiklenir).
- Bind: values geçersizse sessizce varsayılana döner (kayıtta BLL zaten kesin doğrular).
- `PresetEditForm(EffectPreset preset = null)`: Id 0 + dolu alanlar = kopya önceden doldurma; Id dolu = düzenleme (efekt kilitli). Ek public: `PresetName`, `EffectBox`, `Panel`, `SavedPreset`, `SelectEffectByCode`.
- `PresetManagerForm`: `ReloadList(search)` verilen metni arama kutusuna da yazar; ek public: `Confirm` (Func, testte onayı atlatır), `DeleteSelected()`, `BuildDeleteConfirmText(...)` (statik). Silmede `GetPresetUsage` → onay → `DeletePreset(id, kullanımVar)`.
- PNG testi formu `Opacity=0` ile gerçekten gösterip çiziyor (gösterilmemiş formda alt kontroller çizilmiyor, ilk denemede yalnız başlık çubuğu çıktı); std sapma yalnız istemci alanında ölçülüyor. Sandbox bu yüzden etkileşimli masaüstü oturumu ister.
- Eksik servis metodu yok. Öneri: UiTheme'e `ListRowHeight`/`SearchWidth` gibi üyeler gerekirse sonra eklenir; şimdilik mevcut değerlerin katları (`LabelWidth * 2`, `ButtonWidth / 2`) kullanıldı.
- Gerçek oturumla (Login → Presetlerim) elle denemedim.

**git status --short (benim dosyalarım):** `M MyProject.UI/AdminMainForm.cs`, `M MyProject.UI/UserMainForm.cs`, `M MyProject.sln`, `M MyProject.slnx` (diğer görevlerle ortak), `?? MyProject.UI/Presets/`, `?? MyProject.UI/UiTheme.cs`, `?? MyProject.UI/MainMenuExtras.cs`, `?? tools/PresetUiSandbox/`. Geri kalanlar (Editor, Preview, BuiltIn efektler, EffectsSandbox, MyProject.UI.csproj) G16/G13'ün.

**Ne öğrendik?** Parametre paneli efektin şemasından (`EffectDescriptor`) otomatik kurulur: efekt dosyasına yeni bir `uniform float ...// @min @max` satırı yazınca ekran koduna dokunmadan kaydırıcısı ve sayı kutusu belirir; tek doğru kaynak efekt dosyasıdır. Form doğrulama yapmaz, çünkü kural iki yerde yazılırsa birbirinden ayrışır (ve yapay zekâ/komut satırı yüzü formu hiç kullanmaz); form yalnız `SavePreset`'i çağırıp `Message`'ı gösterir, değerleri aralığa sıkıştırma ve "zaten var" kontrolü serviste kalır. Türkçe Windows'ta ekranda 0,85 görünür ama JSON'a her zaman 0.85 yazılır: sayılar `JObject` içine gerçek sayı olarak konur, metne çevrilmez, dolayısıyla kültür etkilemez (testte tr-TR ile doğrulandı).

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- `check.ps1` BM tarafından boş makinede: çıkış 0 (PresetUiSandbox 13). Raporundaki tek KALDI EffectsSandbox hız eşiğiydi (G13'ün; G13-b'de düzeltiliyor).
- preset_list.png ve preset_edit.png'ye baktım: düzgün; ParamPanel kaydırıcı + sayı kutusu, renk örneği + #hex, zarf bölümü, @desc altta.
- Kod: form doğrulama yapmıyor, yalnız BLL; UI'da SQL yok. UiTheme/MainMenuExtras promptla birebir; ana formlarda G16 ile iki satır çakışmadan yan yana.
- G07 için not: `ParamPanel.ValuesChanged` her tikte → editörde `setParam` birleştirmesi (K-026, ≤ 1 sn) tek geri alma adımı yapar; Bind/Reset satırları
  yeniden kurar (referans saklama). Bind geçersiz değerde sessizce varsayılana dönüyor — editörde bu durumda durum çubuğuna uyarı yazılmalı (G07).
