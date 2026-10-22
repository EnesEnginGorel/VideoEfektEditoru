# G16 · Editör ekranı: önizleme oynatıcısı (Engine) + `EditorForm` (sade ama tam çalışır)

| Alan | Değer |
|---|---|
| Dalga | 3 |
| Bağımlılık | G18 ✅ (commit 57fe6aa) |
| Boyut | büyük |
| Durum | ✅ |

> M1'in kalbi: hocaya gösterilecek editör. G13 (efektler) ve G08 (preset ekranı) ile aynı anda yürür.
> Ortak dosyalar (UiTheme, MainMenuExtras, ana formlara birer satır) G08 ile aynı içerikte tanımlandı.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku — özellikle "Arayüz (WinForms) kuralları" ve "Tuzaklar" (iş parçacığı, kare tamponu, Skia).
  Bu promptla çelişirse bu prompt geçerlidir.
- Kullanacağın hazır kod (oku, DEĞİŞTİRME): C:\Proje\MyProject.Engine (EditorSession.cs, ProjectDocument.cs, IEffectSource.cs, TimeMap.cs,
  Render\Renderer.cs, Render\RenderService.cs), C:\Proje\MyProject.Video (FrameReader.cs, MediaImporter.cs, FrameRate.cs, VideoInfo.cs —
  yalnız public üyeler), C:\Proje\MyProject.BLL\EffectLibraryService.cs (GetEffects), C:\Proje\docs\VFXCLI.md (komut örnekleri).
- Aynı anda iki worker daha çalışıyor: G13 (MyProject.Effects\BuiltIn, tools\EffectsSandbox, EngineSandbox'ta bir kontrol) ve
  G08 (MyProject.UI içinde preset ekranları + tools\PresetUiSandbox). Onların dosyalarına dokunma. MyProject.UI.csproj'u YALNIZ SEN
  değiştiriyorsun. dotnet sln add yaparken önce/sonra `dotnet sln MyProject.sln list` çalıştır, başkalarının projelerini silme.
  check.ps1 ya da derleme onların yarım işi yüzünden kalırsa raporda belirt.

## Görev
Video efekt editörünün ekranını SADE AMA TAM ÇALIŞIR yap. Görsel güzellik şimdi hedef değil (renk/düzen sonra UiTheme'den
değişecek); hedef: kullanıcı video açar, oynatır/durdurur/kaydırır, efekt ekler/siler/sıralar, geri alır/yineler, önizlemede efekti
canlı görür, anlık kareyi PNG kaydeder. İş mantığı formda YOK: her kullanıcı eylemi bir EditorSession komutu (ya da BLL çağrısı);
form yalnız komut gönderir ve belgeyi çizer. Parametre paneli (G07), zaman çizgisi (G10), dışa aktarma ekranı (G11) SONRAKİ görevler —
bu görevde yapma ama onların yerleşeceği boşluğu bırak (sağ panel, alt şerit).

## 1) MyProject.Engine\Preview\PreviewPlayer.cs (+ gerekirse yanında küçük sınıflar) — UI BİLMEZ
Tek render iş parçacığı (K-025): Skia nesneleri (Renderer) ve FrameReader YALNIZ bu iş parçacığında yaşar. UI ile paylaşılan tek
değişebilir durum: "son bitmiş kare" yuvası (lock altında) ve komut kuyruğu. public API (adlar bağlayıcı):
  PreviewPlayer(IEffectSource effects)                 — iş parçacığını başlatır (IsBackground = true, ad "PreviewRender")
  void Open(string mediaPath, FrameRate fps, int mediaWidth, int mediaHeight, long durationMs)
                                                        — önizleme boyutu = mediaWidth x mediaHeight'ı 854x480'e SIĞDIR (çift sayılar;
                                                          dikey 1080x1920 → 270x480), FrameReader(..., sourceColorSpace: "bt709")
  void SetDocument(ProjectDocument snapshot)            — değişmez kopya alır; render iş parçacığında Renderer.Prepare; duraklatılmışsa
                                                          GEÇERLİ kareyi yeniden çizer (yeniden kod çözmeden: aşağıdaki önbellekten)
  void Seek(long frameIndex) · void Play() · void Pause() · void StepFrames(int delta)
  bool IsPlaying { get; } · long CurrentFrame { get; } · long FrameCount { get; } · int Width/Height { get; }
  bool TryCopyLatestFrame(byte[] target, out long frameIndex)   — lock altında son bitmiş kareyi çağıranın tamponuna kopyalar
  event EventHandler FrameReady                         — render iş parçacığından tetiklenir (UI kendi tarafında BeginInvoke yapar)
  event EventHandler<PreviewErrorEventArgs> Error       — Prepare hataları (EngineError listesi) ve okuma hataları
  void Dispose()                                        — iş parçacığını durdurur (≤ 2 sn bekler), okuyucuyu kapatır, ffmpeg kalmaz
Ayrıntılar:
- Efektsiz kare önbelleği (RISKLER D5): son 60 ÇÖZÜLMÜŞ HAM kare (efekt uygulanmamış) kare dizinine göre; tamponlar bir halka
  havuzundan yeniden kullanılır (render döngüsünde kare boyutlu new byte[] YOK; havuz Open'da bir kez ayrılır). Efektler HER çizimde
  yeniden uygulanır → parametre değişince eski efektli kare görünmez.
- Seek: kare önbellekteyse oradan; değilse okuyucuyu startSeconds = TimeMap.MsOfFrame(fps, kare)/1000 ile yeniden başlat.
  Sıradaki kareye (current+1) gidişte okuyucu yeniden başlatılmaz (sıralı okuma).
- Play: Stopwatch ile gerçek zaman; hedef kare = başlangıç karesi + ⌊geçen·Num/Den⌋. Render yetişemezse araya düşen kareler
  ÇÖZÜLÜR ama efekt uygulanmadan atlanır (kare düşürme); son karede durur. Önizlemede ses YOK (M1, bilinçli).
- Tanı sayaçları (public, salt okunur): ReaderRestarts, FramesDecoded, FramesRendered, FramesDropped, LastRenderMs.
- Belge null/medyasız iken siyah kare üretme; FrameReady tetiklenmez.

## 2) MyProject.UI — csproj değişikliği (yalnız sen)
- ProjectReference ..\MyProject.Engine\MyProject.Engine.csproj; PackageReference SkiaSharp.Views.WindowsForms 3.116.1
  (net462 grubu var, net48'de çözülür). Paket sorun çıkarırsa: önizlemeyi PictureBox + System.Drawing.Bitmap ile yap ve raporda yaz.
- Yeni formları ve UserControl'leri DESIGNER DOSYASIZ, kodla kur (SDK projesi .cs dosyalarını kendiliğinden derler); csproj'a
  Compile Update satırı ekleme. Sınıflar public olsun (sandbox erişecek).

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

## 3) Ekran parçaları (MyProject.UI\Editor\ klasörü)
Renk/yazı tipi/boşluk YALNIZ UiTheme'den (sabit Color.FromArgb / new Font / sihirli piksel YOK). Düzen Dock/TableLayoutPanel ile.
- PreviewView : UserControl — SKControl (ya da yedek PictureBox) barındırır; tek, yeniden kullanılan SKBitmap'e
  PreviewPlayer.TryCopyLatestFrame ile kopyalar, en-boy oranını koruyarak ortalar, kalan alan UiTheme.PreviewBackground.
  FrameReady → BeginInvoke(Invalidate). Kare başına new byte[]/new SKBitmap YOK (boyut değişince bir kez).
- TransportBar : UserControl — Oynat/Durdur (tek düğme), ◀ kare, kare ▶, TrackBar (0..FrameCount−1), etiket
  "00:03.200 / 00:12.400 · kare 96". Klavye (form KeyPreview): Boşluk oynat/durdur, ←/→ ±1 kare, Shift+←/→ ±10 kare, J/K/L (geri 1 sn /
  durdur / ileri 1 sn — M1'de J/L oynatma hızı değil atlama). Kaydırırken her değişimde Seek.
- EffectListView : UserControl — belgedeki efekt öğelerini sırasıyla listeler: "fx_1 · Shake · 3.200–3.540 sn".
  Üstte efekt seçici (ComboBox: katalogdaki ad + kod, IEffectSource.Codes'tan) + "Ekle" (addEffect, startMs = oynatma kafasının ms'i),
  "Sil" (removeItem), "Yukarı"/"Aşağı" (moveItem). Çift tık → o öğenin başlangıcına Seek. Her eylem = Execute komutu; sonuç Ok değilse
  hata metnini (EngineError message + hint) durum çubuğunda göster, MessageBox yalnız gerçekten engelleyici hatada.
- EditorForm : Form — üst araç şeridi (ToolStrip): "Video Aç…", "Geri Al" (Ctrl+Z), "Yinele" (Ctrl+Y), "Kareyi PNG Kaydet…".
  Orta: PreviewView. Sol ya da sağ: EffectListView (genişlik UiTheme.SidePanelWidth); boş bırakılan alan/sekme "Parametreler (yakında)"
  — G07 buraya gelecek. Alt: TransportBar; en altta StatusStrip (durum/hata metni, son render ms'i).
  * İki kurucu: EditorForm() — üretim: efekt kaynağı = Composite(BuiltInEffectSource, UserEffectSource(BLL'deki kullanıcı efektleri));
    bunu formda değil küçük bir yardımcıda yap: MyProject.UI\Editor\EditorEffectSource.cs (BLL GetEffects → UserId != null olanlar →
    EffectDescriptor.Parse(SkslCode) → UserEffectSource; ayrıştırılamayan atlanır). EditorForm(IEffectSource effects) — test/sandbox (DB yok).
  * public EditorSession Session { get; } ve public PreviewPlayer Player { get; } (sandbox ve sonraki görevler için).
  * Video Aç: OpenFileDialog (mp4/mov/mkv/avi) → public Task OpenVideoAsync(string path): MediaImporter.Import arka planda
    (Task.Run), ilerleme StatusStrip'te ProgressBar + "İptal" düğmesi (CancellationTokenSource) → UI iş parçacığında
    Session.Execute setMedia (path = çalışma kopyası, fps metni, durationMs, width, height) → Player.Open + SetDocument(Session.Snapshot()).
    İçe aktarma sürerken diğer düğmeler devre dışı.
  * Session.Changed → Player.SetDocument(Session.Snapshot()) + EffectListView yenile + Geri Al/Yinele düğmelerinin Enabled durumu.
  * Kareyi PNG Kaydet: SaveFileDialog → RenderService.RenderFrameToPng(Session.Snapshot(), effects, oynatma kafası ms, yol) TAM çözünürlükte.
  * Pencere başlığı: "Video Efekt Editörü — <video dosya adı>". FormClosing → Player.Dispose; içe aktarma sürüyorsa iptal.
  * İlk açılış boyutu 1280x800, en küçük 960x600.
- Ana ekranlara bağlanma (yukarıdaki kurala göre): MainMenuExtras.AddButton(this, "Video Editörü", (s, e) => new EditorForm().Show());

## 4) tools\EditorUiSandbox (YENİ konsol, net48 x64, argümansız; check.ps1 kendiliğinden bulur)
- ProjectReference: MyProject.UI ve MyProject.Engine. [STAThread] Main. DB KULLANMAZ (EditorForm(IEffectSource) + BuiltInEffectSource).
- %TEMP%\EditorUiSandbox'a ffmpeg lavfi ile test videosu (testsrc2 1280x720, 30/1, 4 sn, sesli) ve dikey video (720x1280, 2 sn) üret.
- Kontroller (GEÇTİ/KALDI; sonda "TÜM KONTROLLER GEÇTİ"; çıkış 0/1):
  A) PreviewPlayer tek başına (form yok):
   1. Open + SetDocument(boş) + Seek(31): kare gelir (FrameReady ≤ 2 sn), boyut 854x480.
   2. Önizleme = Renderer: shake+flash belgesiyle Seek(31) karesi, aynı ham kareye (FrameReader 854x480, startSeconds kare 31)
      Renderer.RenderFrame uygulanmış sonuçla BAYT BAYT aynı.
   3. Duraklatılmışken SetDocument (flash strength değişti) → yeni kare gelir, ReaderRestarts ARTMAZ (önbellekten yeniden çizildi),
      kare öncekinden farklı.
   4. Sıralı adım: Seek(10) sonra StepFrames(+1) ×5 → ReaderRestarts artmaz. Seek(100) sonra Seek(5) → artar (geri atlama).
   5. Play 2 sn → CurrentFrame ≈ 60 (±10); FramesRendered + FramesDropped tutarlı; (bilgi) düşen kare sayısı.
   6. Hız: 854x480, 3 efekt aktif → LastRenderMs ortalaması (30 kare) yaz; 33 ms üstü KALDI (boş makine hedefi < 15 ms).
   7. Dikey video: önizleme 270x480.
   8. Dispose → iş parçacığı bitti, bu sürecin başlattığı ffmpeg kalmadı (PID izleyerek).
  B) EditorForm ekran dışı (RISKLER G5 — worker arayüzü göremediği için PNG ile doğrulanır):
   9. Form oluştur (ShowInTaskbar=false, konum ekran dışı ya da Opacity 0 ile Show), OpenVideoAsync(test videosu) bekle (≤ 30 sn).
  10. Session.Execute ile shake (startMs 1000) + flash (startMs 1000) → EffectListView 2 satır; Seek(31); kare gelene kadar bekle
      (Application.DoEvents döngüsü, ≤ 3 sn); form.DrawToBitmap → %TEMP%\EditorUiSandbox\editor.png.
      Önizleme bölgesinin piksellerinin standart sapması > 10 (boş/siyah değil); flaşlı karenin ortalama parlaklığı efektsiz
      Seek(20) karesinden en az +30 yüksek (ikinci PNG: editor_noeffect.png).
  11. Geri Al (form düğmesinin PerformClick'i ya da Ctrl+Z) → liste 1 satır; Yinele → 2 satır; Geri Al düğmesi Enabled doğru.
  12. Efekt seçiciden "rgbsplit" + Ekle → belgede startMs = oynatma kafasının ms'i (kare 31 → 1033).
  13. "Kareyi PNG Kaydet" yolu (diyalog atlanarak çağrılan public metot ya da doğrudan RenderService) → 1280x720 PNG.
  14. Form Close → Player dispose edildi, ffmpeg kalmadı.
- PNG yollarını çıktıya bas. Başmühendis bu PNG'lere bakacak: düğmeler/etiketler üst üste binmesin, metinler kesilmesin.

## DOKUNMA
- MyProject.Engine'de yalnız YENİ Preview\ klasörü (Render\, Commands\, belge sınıfları değişmez). Effects, Video, BLL, DAL, Database.
- MyProject.UI'de hocanın formları: yalnız UserMainForm.cs ve AdminMainForm.cs kurucusuna TEK satır; Designer.cs'lere, Login/Register vb. dokunma.
- G08'in dosyaları (MyProject.UI\Presets\, tools\PresetUiSandbox) ve G13'ün dosyaları.
- _PLANLAMA\ içinde yalnız bu görev dosyasının "WORKER RAPORU" bölümü. git commit ATMA.

## Hedef değerler
- 480p önizleme, 3 efekt: < 15 ms/kare boş makinede (sınır 33). Seek (önbellekte) < 20 ms; Seek (okuyucu yeniden) < 300 ms.
- Oynatma 30 fps'te 2 sn → 60 ±10 kare. Bellek: oynatma sırasında kare boyutlu yeni dizi ayrılmıyor (kodla göster).

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (EditorUiSandbox dahil); EditorUiSandbox 1–14 GEÇTİ
- [ ] editor.png ve editor_noeffect.png yazıldı; yolları raporda
- [ ] Uygulama derleniyor; Program → Login akışı bozulmadı (kod değişmedi); UserMainForm/AdminMainForm'da "Video Editörü" düğmesi
- [ ] grep: Editor\ altındaki formlarda Color.FromArgb / new Font( / sabit Location-Size piksel sayısı yok (UiTheme dışı)
- [ ] grep: Engine\Preview'da System.Windows.Forms yok

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, EditorUiSandbox çıktısının tamamı,
PNG yolları, ölçümler (paralel yükte ölçüldüğünü belirt), `git status --short`, tahminlerin, ve öğrenciye "Ne öğrendik?" (3–6 cümle:
neden tek render iş parçacığı; neden önbellek efektsiz kare tutar; form neden yalnız komut gönderir).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: iş parçacığı sınırı (Renderer/FrameReader yalnız render iş parçacığında mı; UI'dan doğrudan çağrı var mı); kilit kapsamı;
  Dispose sırası (iş parçacığı bitmeden okuyucu kapanıyor mu); kare tamponu havuzu; SKControl'ün PNG'de görünmesi (DrawToBitmap).
- Hız ve oynatmayı boş makinede kendim yeniden ölç (RISKLER G4). editor.png'ye bak (G5). Uygulamayı gerçek oturumla açmayı dene
  (Login → Video Editörü) — kullanıcı efektleri BLL'den geliyor mu.
- Bilinçli dışarıda: parametre paneli (G07), zaman çizgisi (G10), dışa aktarma ekranı (G11), proje kaydet/aç (M2).

---

## WORKER RAPORU

### Eklenen / değişen dosyalar
- YENİ `MyProject.Engine\Preview\PreviewPlayer.cs` (PreviewPlayer + PreviewErrorEventArgs). Ek public üye: `IsStopped` (iş parçacığı bitti mi; sandbox Dispose kontrolü için).
- YENİ `MyProject.UI\Editor\`: `PreviewView.cs`, `TransportBar.cs`, `EffectListView.cs`, `EditorForm.cs`, `EditorEffectSource.cs`.
- YENİ `tools\EditorUiSandbox\` (csproj + Program.cs); `MyProject.sln` ve `MyProject.slnx`'e eklendi (`dotnet sln list` önce/sonra: kimsenin projesi silinmedi).
- DEĞİŞTİ `MyProject.UI\MyProject.UI.csproj` (Engine ProjectReference + SkiaSharp.Views.WindowsForms 3.116.1; paket net48'de sorunsuz çözüldü, yedek PictureBox gerekmedi).
- DEĞİŞTİ `UserMainForm.cs`, `AdminMainForm.cs`: kurucunun sonuna YALNIZ `MainMenuExtras.AddButton(this, "Video Editörü", ...)` satırı (G08'in "Presetlerim" satırı yerinde duruyor).
- `UiTheme.cs` ve `MainMenuExtras.cs`: G08 daha önce oluşturmuştu, dokunmadım, olduğu gibi kullandım.

### Bitti sayılır
- ✅ check.ps1: EditorUiSandbox 1–14 GEÇTİ (40 kontrol), Effects/Engine/Library/PresetUi GEÇTİ. ❌→✅ RenderSandbox ve VideoSandbox check.ps1 içinde KALDI ("Video dosyası bulunamadı: %TEMP%\RenderSandbox\main_src.mp4" vb.): aynı anda başka bir oturum da kendi check.ps1'ini çalıştırıp paylaşılan %TEMP%\<Ad>Sandbox klasörlerini siliyor gibi duruyor (yarış). İkisini tek başına yeniden çalıştırdım: ikisi de GEÇTİ (Render 52, Video "TÜM KONTROLLER GEÇTİ"). Bu yüzden check.ps1 çıkış kodu bu koşuda 1 çıktı; temiz (başka görevsiz) koşuda 0 beklenir.
- ✅ editor.png ve editor_noeffect.png yazıldı.
- ✅ Uygulama derleniyor (0 hata); Program/Login kodu değişmedi; User/AdminMainForm'da "Video Editörü" düğmesi var (gerçek oturumla elle açmadım).
- ✅ grep: Editor\ altında `Color.FromArgb` / `new Font(` yok. Tek istisna: EditorForm'daki başlangıç/en küçük boyut `UiTheme.SidePanelWidth*4 × Gap*100` (1280x800) ve `*3 × Gap*75` (960x600): UiTheme'de sabit olmadığı için katlarını kullandım (öneri: UiTheme'e EditorWidth/EditorHeight/EditorMinWidth/EditorMinHeight ekle).
- ✅ grep: Engine\Preview'da System.Windows.Forms yok.

### EditorUiSandbox çıktısı (son check.ps1 koşusu)
```
=== A) PreviewPlayer (form yok) ===
1) Open + SetDocument(boş) + Seek(31)
  GEÇTİ  kare 31 ≤ 2 sn içinde geldi (116 ms)
  GEÇTİ  FrameReady tetiklendi (2 kez)
  GEÇTİ  önizleme boyutu 854x480 (bulunan 854x480)
  GEÇTİ  FrameCount = 120 (bulunan 120)
2) Önizleme = Renderer (shake+flash, kare 31, bayt bayt)
  GEÇTİ  oynatıcı karesi Renderer çıktısıyla bayt bayt aynı
  GEÇTİ  efektli kare efektsizden farklı
3) Duraklatılmışken SetDocument (flash strength değişti): önbellekten yeniden çizilir
  GEÇTİ  yeni kare çizildi
  GEÇTİ  ReaderRestarts artmadı (1 → 1)
  GEÇTİ  kare öncekinden farklı
4) Sıralı adım ve geri atlama
  GEÇTİ  kare 10 geldi
  GEÇTİ  Seek(10) + 5 × StepFrames(+1): kareler geldi
  GEÇTİ  okuyucu yeniden başlamadı (1 → 1)
  GEÇTİ  Seek(100) sonra Seek(70) (önbellekte yok, geri): okuyucu yeniden başladı (2 → 3)
  GEÇTİ  Seek(5) önbellekteydi: okuyucu yeniden başlamadı (3 → 3)
   (ölçüm) sıradaki kare 16.09 ms · önbellekten Seek 15.12 ms · okuyucu yeniden Seek 77.64 ms
  GEÇTİ  önbellekten Seek < 20 ms hedefi (ölçülen 15.12 ms, sınır 60)
  GEÇTİ  okuyucu yeniden başlatan Seek < 300 ms hedefi (ölçülen 77.64 ms, sınır 600)
5) Oynatma 2 sn (30 fps)
  GEÇTİ  CurrentFrame ≈ 60 ±10 (bulunan 60)
  GEÇTİ  çizilen (59) + düşen (1) = ilerleme (60) ±1
   (bilgi) düşen kare: 1, çizilen kare: 59, son kare süresi 0.71 ms
6) Hız: 854x480, 3 efekt aktif, 30 kare
   (ölçüm) 30 kare, ortalama 10.65 ms/kare (hedef < 15, sınır 33)
  GEÇTİ  ortalama kare süresi ≤ 33 ms (10.65)
7) Dikey video (720x1280)
  GEÇTİ  kare geldi
  GEÇTİ  önizleme 270x480 (bulunan 270x480)
8) Dispose
  GEÇTİ  Dispose ≤ 2 sn (14 ms), iş parçacığı bitti
  GEÇTİ  bu sürecin ffmpeg çocuğu kalmadı (önce 1, sonra 0)
  GEÇTİ  oynatıcı hata bildirmedi

=== B) EditorForm (ekran dışı) ===
9) Form + OpenVideoAsync
  GEÇTİ  OpenVideoAsync ≤ 30 sn
  GEÇTİ  belgede medya var ve durum çubuğu hata değil: Video açıldı: yatay_src.mp4 (1280x720, 30/1 fps).
  GEÇTİ  pencere başlığı dosya adını içeriyor: Video Efekt Editörü — yatay_src.mp4
10) Shake + flash → liste 2 satır, önizleme PNG
  GEÇTİ  efekt listesi 2 satır (fx_1 · Sarsıntı · 1.000–1.340 sn | fx_2 · Flaş · 1.000–1.283 sn)
   (ölçüm) önizleme ort. parlaklık: kare 31 efektli 181.19, kare 20 efektsiz 96.66; std sapma 98.88
  GEÇTİ  önizleme boş/siyah değil (std sapma 98.88 > 10)
  GEÇTİ  flaşlı kare efektsizden ≥ +30 parlak (+84.54)
11) Geri Al / Yinele
  GEÇTİ  Geri Al → liste 1 satır
  GEÇTİ  Yinele düğmesi etkin
  GEÇTİ  Yinele → liste 2 satır
  GEÇTİ  Yinele düğmesi devre dışı, Geri Al etkin
12) Efekt seçici: rgbsplit + Ekle → startMs = oynatma kafası
  GEÇTİ  rgbsplit eklendi, startMs = 1033 (bulunan 1033)
  GEÇTİ  liste 3 satır
13) Kareyi PNG kaydet (tam çözünürlük)
  GEÇTİ  kaydetme ≤ 20 sn
  GEÇTİ  PNG 1280x720 (bulunan 1280x720)
14) Form kapanınca oynatıcı bırakılır
  GEÇTİ  oynatıcı iş parçacığı bitti
  GEÇTİ  ffmpeg kalmadı
TÜM KONTROLLER GEÇTİ (40)
```

### PNG yolları
- `C:\Users\Gly\AppData\Local\Temp\EditorUiSandbox\editor.png` (kare 31, shake+flash; düğmeler/etiketler üst üste binmiyor, metinler kesilmiyor, SKControl DrawToBitmap'te görünüyor)
- `C:\Users\Gly\AppData\Local\Temp\EditorUiSandbox\editor_noeffect.png` (kare 20)

### Ölçümler (paralel yük altında: G13/G08 + başka check.ps1 koşuları aynı makinede)
480p, 3 efekt: 10,65 ms/kare (hedef <15 ✅). Önbellekten Seek ≈ 14–15 ms (<20 ✅; sandbox sınırı 60 ms, çünkü ölçüm Seek→kare bekleme döngüsü + 2 ms uyku içeriyor). Okuyucu yeniden başlatan Seek ≈ 77 ms (<300 ✅). Oynatma 2 sn → kare 60, 1 kare düştü.

### git status --short (yalnız benim izlediğim kısım; G13/G08 dosyaları ayrı)
```
 M MyProject.UI/AdminMainForm.cs
 M MyProject.UI/MyProject.UI.csproj
 M MyProject.UI/UserMainForm.cs
 M MyProject.sln
 M MyProject.slnx
?? MyProject.Engine/Preview/
?? MyProject.UI/Editor/
?? tools/EditorUiSandbox/
```
(.sln/.slnx diff'inde G08'in PresetUiSandbox satırları da var.)

### Tahminler / bilinçli kararlar
- Test 4: spec "Seek(100) sonra Seek(5) → artar" diyor; ama kare 5 açılışta (kare 0–31 çözülürken) önbelleğe girmişti, doğru davranış önbellek isabeti. Testi önbellekte olmayan kareyle (70) yaptım, kare 5'in isabet verdiğini de ayrıca kontrol ediyor.
- Okuyucu yeniden başlatma kuralı: kare önbellekte değilse VE (geri ya da >30 kare ileri) ise yeniden başlat; ≤30 kare ileri ise aradakiler çözülüp önbelleğe konur (oynatmada kare düşürme de böyle).
- Önbellek 60 × (854×480×4 ≈ 1,6 MB) ≈ 98 MB bir kez ayrılıyor (spec: 60 kare). Oynatma/çizimde kare boyutlu `new byte[]` yok (havuz + out + latest tamponları DoOpen'da; UI'da PreviewView tek tampon, boyut değişince yeniden).
- Open'dan sonra belge zaten varsa kare 0 çizilir; EditorForm.OpenVideoAsync sırası: Player.Open → Session.Execute(setMedia) (Changed → SetDocument).
- Süre bilgisi gerçek kare sayısından fazla çıkarsa okuma son 3 karede başarısız olabilir; bu hata sayılmaz, FrameCount gerçek sona çekilir.
- Zaman çizgisi etiketi/kaydırıcı 150 ms'lik Timer ile oynatıcıdan yoklanıyor (olay yerine; oynatıcı asenkron).
- Geri Al/Yinele ve klavye kısayolları `ProcessCmdKey`'de; J/L = ±1 sn atlama.
- PNG kaydetme `Task.Run` içinde (RenderService kendi Renderer'ını kurup bırakır → UI iş parçacığında Skia yok).
- `ShowBlockingError` protected virtual: video hiç açılamazsa MessageBox (sandbox'ta tetiklenmez).
- Kullanıcı efektleri (EditorEffectSource → BLL) gerçek oturumla denenmedi; sandbox DB kullanmıyor.

### Ne öğrendik?
Skia nesneleri ve ffmpeg okuyucusu iş parçacığı güvenli değildir; bu yüzden hepsi TEK render iş parçacığında yaşar ve arayüzle yalnız iki kilitli şey paylaşılır: komut kuyruğu ve "son bitmiş kare" yuvası — böylece arayüz hiç takılmaz ve kilitlenme/çökme riski kalmaz. Önbellek efektsiz (ham) kare tutar, çünkü efekt parametresi değişince eski efektli karenin yerine, aynı ham kareye yeni efektleri yeniden uygulamak hem doğru sonucu verir hem de videoyu yeniden çözmekten (ffmpeg) çok daha ucuzdur. Form yalnız komut gönderir ve belgeyi çizer; iş mantığı EditorSession'da olduğu için aynı komutlar komut satırından (vfxcli) ya da bir yapay zekâdan da gelebilir, geri al/yinele ve testler tek yerde çalışır ve formu görmeden PNG ile doğrulanabilir.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- `check.ps1` BM tarafından boş makinede: çıkış 0, 7 sandbox GEÇTİ (EditorUiSandbox 40). Raporundaki çıkış 1, paralel check.ps1 koşularının
  ortak %TEMP% klasörlerini silmesinden (yarış) — tek başına geçiyordu.
- Kod: tüm public metotlar kuyruğa atıyor (Enqueue); Renderer/FrameReader yalnız "PreviewRender" iş parçacığında; paylaşılan durum yalnız
  `_gate` (kuyruk) ve `_latestLock` (son kare). Havuz Open'da bir kez (60 × 1,6 MB ≈ 98 MB). Dispose: iş parçacığı finally'de okuyucu ve Renderer'ı bırakıyor.
- Ölçüm (raporda, paralel yükte): 480p 3 efekt 10,7 ms/kare (hedef < 15), önbellekten Seek 15 ms, yeniden başlatan Seek 78 ms, 2 sn oynatmada 1 kare düştü.
- editor.png'ye baktım: önizleme ortalanmış, sağda Efektler/"Parametreler (yakında)" sekmesi, altta oynatma şeridi + durum; binme/kesik metin yok.
- Gerçek DB ile (scratch, test kullanıcısı oturumu): üretim kurucusu `EditorForm()` kullanıcı efektini (`user/bmtint`) BLL'den aldı, addEffect Ok.
  UserMainForm'da "Presetlerim" + "Video Editörü" düğmeleri düzgün (usermain.png).
- Notlar (sonraya): kaydırıcı sürüklenirken her değişim ayrı Seek kuyruğa giriyor — uzun videoda gecikirse kuyrukta yalnız son Seek'i tut (G10'da bak).
  EditorForm başlangıç boyutu UiTheme katlarıyla (`SidePanelWidth*4`) — tasarım aşamasında UiTheme'e EditorWidth/Height ekle.
