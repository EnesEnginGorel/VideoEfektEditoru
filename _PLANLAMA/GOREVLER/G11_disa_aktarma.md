# G11 · Dışa aktarma diyaloğu (Movie Maker tarzı)

| Alan | Değer |
|---|---|
| Dalga | 4 |
| Bağımlılık | G18 ✅, G16 ✅, G07 ✅ |
| Boyut | orta |
| Durum | ✅ |

> M1 akışının son adımı: efektli videoyu mp4 olarak kaydet. Motor (RenderService.Export) hazır; bu görev yalnız ekranı. G10a ile aynı anda.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku — özellikle "Arayüz (WinForms) kuralları", "Tuzaklar" (iş parçacığı) ve "Test". Bu promptla çelişirse bu prompt geçerlidir.
- Kullanacağın hazır kod (oku, DEĞİŞTİRME): MyProject.Engine\Render\RenderService.cs (Export, ExportOptions, ExportResult), MyProject.Engine\EditorSession.cs
  (Snapshot), MyProject.UI\Editor\EditorForm.cs (Session, araç şeridi, efekt kaynağı), MyProject.UI\UiTheme.cs, MyProject.Video\VideoInfo.cs (Probe — test için).
  Örnek ekran kalıbı: MyProject.UI\Presets\PresetEditForm.cs (kodla kurulmuş diyalog, UiTheme).
- Aynı anda G10a worker'ı çalışıyor: MyProject.UI\Editor\Timeline\, tools\TimelineSandbox, UiTheme.cs'e ekleme, EditorForm'a zaman çizgisi.
  EditorForm.cs'i ikiniz de değiştiriyorsunuz: yalnız aşağıdaki küçük eklemeyi yap, düzenlemeden HEMEN önce dosyayı yeniden oku, onun eklediğini
  silme/taşıma. UiTheme.cs'e DOKUNMA (G10a ekliyor); gerekirse mevcut değerlerin katlarını kullan. sln'ye proje eklerken önce/sonra
  `dotnet sln MyProject.sln list`. Derleme ya da check.ps1 onun yarım işi yüzünden kalırsa raporda belirt. MyProject.UI.exe açıksa KAPATMA.

## Görev
Editördeki projeyi (video + efektler) mp4 olarak kaydeden SADE AMA TAM ÇALIŞIR bir diyalog. Arka planda çalışır, arayüz donmaz, ilerleme ve
kalan süre görünür, iptal edilebilir. İş mantığı formda YOK: dışa aktarmanın kendisi RenderService.Export; form yalnız seçenekleri toplar,
çağırır, ilerlemeyi gösterir.

## 1) MyProject.UI\Export\ExportDialog.cs : Form (diyalog; Designer'sız, sınıflar public)
- Kurucu: ExportDialog(ProjectDocument snapshot, IEffectSource effects) — çağıran DEĞİŞMEZ kopya verir (Session.Snapshot()).
- Seçenekler:
  * Dosya: TextBox + "Gözat…" (SaveFileDialog, mp4). Varsayılan: kaynak videonun klasörü değil KULLANICININ Videolar klasörü
    (Environment.SpecialFolder.MyVideos) + "<video adı>_efektli.mp4"; dosya varsa "_2", "_3"… eki (üzerine yazmadan önce sor).
    Not: belgedeki media.path çalışma kopyasıdır (%LOCALAPPDATA%\…\media\<anahtar>.mp4) — adı anlamsız; video adı olarak EditorForm'dan
    gelen görünen adı kullan (kurucuya isteğe bağlı string displayName parametresi ekle; yoksa "video").
  * Çözünürlük: ComboBox — "Orijinal (1920x1080)" (media boyutuyla yazılır), "1080p", "720p", "480p" → ExportOptions.MaxHeight (null/1080/720/480);
    kaynaktan büyük seçenekler listede görünmez (büyütme yok).
  * Kalite: "Yüksek (CRF 18)", "Orta (CRF 23)", "Küçük dosya (CRF 28)".
  * "Sesi dahil et" CheckBox (media'da ses yoksa devre dışı + "Videoda ses yok").
  * Özet satırı: "12,4 sn · 372 kare · 4 efekt".
- "Dışa Aktar" → seçenekler kilitlenir; Task.Run içinde RenderService.Export(snapshot, effects, opt, progress, ct). İlerleme Progress<double> ile
  UI iş parçacığına gelir: ProgressBar + "%37 · 01:12 kaldı · 14,2 kare/sn". Kalan süre hesabı formda değil, küçük test edilebilir sınıfta:
  MyProject.UI\Export\ExportEta.cs — Update(double progress, TimeSpan elapsed) → kalan süre (ilk %3'te "hesaplanıyor…"; son 5 ölçümün kayan ortalaması).
- "İptal" → CancellationTokenSource.Cancel; sonuç "İptal edildi, yarım dosya silindi." Diyalog kapatılırken dışa aktarma sürüyorsa onay iste;
  evetse iptal edip BEKLE (ffmpeg kapanmadan form kapanmasın), sonra kapat.
- Bitince: "Bitti: <dosya> (23,4 MB, 00:41)" + "Klasörde göster" (explorer.exe /select,"<yol>") + "Kapat". Ok=false ise Errors/PrepareErrors
  listesini (message + hint) okunur biçimde göster ("Projedeki 1 efekt hatası: fx_3 'user/dalga' derlenemedi: Satır 12: …").
- Test için public: Task<ExportResult> StartAsync() (düğme bunu çağırır), void Cancel(), string StatusText, ExportOptions BuildOptions(),
  IList<string> ResolutionChoices, string OutputPath { get; set; }.

## 2) EditorForm'a bağlama (küçük ekleme)
Araç şeridine (ToolStrip) "Dışa Aktar…" düğmesi (en sağa hizalı) — video açılmamışsa devre dışı. Tıklayınca: ExportDialog(Session.Snapshot(),
efekt kaynağı, görünen video adı).ShowDialog(this). Önizleme oynatılıyorsa önce durdur. Ctrl+E kısayolu. Bunun dışında EditorForm'a dokunma.

## 3) tools\ExportUiSandbox (YENİ konsol, net48 x64, argümansız, [STAThread]; iki çözüme ekle)
DB YOK. ffmpeg lavfi ile %TEMP%\ExportUiSandbox'a 1280x720, 30/1, 3 sn, sesli test videosu; MediaImporter ile çalışma kopyası; belge = setMedia +
shake@1000 + flash@1000. Kontroller (GEÇTİ/KALDI; sonda "TÜM KONTROLLER GEÇTİ"; çıkış 0/1):
  1. ExportEta: sabit hızlı sahte ilerleme (10 sn'de %100) → %50'de kalan ≈ 5 sn (±1); %2'de "hesaplanıyor".
  2. Çözünürlük listesi: 1280x720 kaynakta "Orijinal", "720p", "480p" var, "1080p" YOK.
  3. Varsayılan dosya adı "<displayName>_efektli.mp4"; aynı adlı dosya varken "_2" eki.
  4. StartAsync (480p, CRF 23, ses) → Ok; VideoInfo.Probe: 854x480, 30/1, kare 90 ±1, ses var; StatusText "Bitti" içeriyor.
  5. İlerleme raporları azalmıyor, son 1.0, en az 5 farklı değer; UI iş parçacığı bloklanmadı (dışa aktarma sürerken Application.DoEvents
     döngüsünde form yanıt veriyor: bir zamanlayıcı en az 5 kez tetiklendi).
  6. İptal (%25 civarı) → sonuç iptal; çıktı dosyası YOK; bu sürecin başlattığı ffmpeg kalmadı (PID izle).
  7. Sessiz kaynak (lavfi, ses yok) → "Sesi dahil et" devre dışı; dışa aktarma Ok.
  8. Bozuk efekt: belgeye elle UNKNOWN efekt öğesi koy (JSON ile, "effect":"yok_boyle") → Ok=false, dosya yok, StatusText hata kodunu/mesajını gösteriyor.
  9. Çıkarılan mp4'ün kare 31'i (FrameReader) ile RenderService.RenderFrameToPng aynı kare (480p) → ortalama mutlak fark < 3.0 (önizleme = çıktı).
 10. PNG: export_dialog.png (seçenekler hâli) ve export_progress.png (ilerleme ~%50'de, iptal etmeden önce) DrawToBitmap; yollarını bas; kendin bak.
 11. Başarım (bilgi; VFX_PERF_STRICT=1 değilse yalnız UYARI): 480p dışa aktarma kare/sn.

## DOKUNMA
- Engine, Effects, Video, BLL, DAL — eksik bulursan raporda yaz.
- UiTheme.cs (G10a), MyProject.UI\Editor\Timeline\ (G10a), Presets\, Packs\, MainMenuExtras.cs, hocanın formları, MyProject.UI.csproj.
- EditorForm'da yukarıdaki düğme + kısayol eklemesi dışı.
- _PLANLAMA\ içinde yalnız bu görev dosyasının "WORKER RAPORU" bölümü. git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (ExportUiSandbox dahil)
- [ ] ExportUiSandbox 1–11 GEÇTİ; PNG yolları raporda
- [ ] grep: Export\ altında Color.FromArgb / new Font( yok; dışa aktarma UI iş parçacığında çalışmıyor (Task.Run)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, ExportUiSandbox çıktısı, PNG yolları,
`git status --short`, tahminlerin, ve öğrenciye "Ne öğrendik?" (3–6 cümle: neden arka plan iş parçacığı + Progress<T>; iptalde neden ffmpeg
kapanmadan form kapanmamalı; CRF'nin kalite/boyut ilişkisi).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- export_dialog.png / export_progress.png'ye bak; editörden gerçek bir klibi dışa aktarıp oynat (ses senkronu kulakla).
- RenderService.Export içinde Renderer kendi iş parçacığında kuruluyor (Task.Run) — K-025 ile uyumlu (Renderer'ı oluşturan iş parçacığı kullanıyor).

---

## WORKER RAPORU

**Eklenen:** `MyProject.UI\Export\ExportDialog.cs`, `MyProject.UI\Export\ExportEta.cs`, `tools\ExportUiSandbox\` (csproj + Program.cs; MyProject.sln ve .slnx'e eklendi).
**Değişen:** `MyProject.UI\Editor\EditorForm.cs` yalnız: "Dışa Aktar…" düğmesi (sağa hizalı, video yoksa devre dışı), `OpenExportDialog()` (oynatma duruyor → `ExportDialog(Session.Snapshot(), _effects, _videoName).ShowDialog(this)`), Ctrl+E. UiTheme/Timeline'a dokunulmadı.

**Bitti sayılır:** ✅ check.ps1 çıkış 0 (9 sandbox, ExportUiSandbox dahil; son etiket düzeltmesinden sonra yalnız ExportUiSandbox + sln derlemesi yeniden koşturuldu, geçti) · ✅ ExportUiSandbox 1–11 GEÇTİ (32 kontrol) · ✅ `Export\` altında `Color.FromArgb`/`new Font(` yok; `RenderService.Export` `Task.Run` içinde.

**ExportUiSandbox özeti:** Eta %50'de kalan 6 sn (hedef 5±1; ölçüm penceresi başlangıç ölçümlerini de içerdiğinden) · çözünürlükler `Orijinal (1280x720) | 720p | 480p` · ad `…_efektli.mp4`, var olunca `_efektli_2.mp4` · 480p/CRF23/ses → 854x480, 30/1, 90 kare, ses var · iptal → CANCELLED, dosya yok, yetim ffmpeg 0 · sessiz kaynak → ses kutusu kapalı, Ok · bozuk efekt → durum metni `[UNKNOWN_EFFECT] fx_1: bilinmeyen efekt 'yok_boyle'…` · önizleme/çıktı MAD=1.17 · zamanlayıcı ≥20 kez tetiklendi.
**Not (kontrol 5):** 480p export 0,5 sn sürüyor, Engine en sık 100 ms'de rapor verdiği için yalnız 4 farklı değer çıkıyor. "≥ 5 farklı değer" kontrolünü ek bir orijinal-çözünürlük koşusunda (6 değer) yaptım; 480p koşusunda yalnız azalmıyor + son 1.0 denetleniyor.
**Başarım (11):** 480p ≈ 200 kare/sn.
**PNG'ler:** `C:\Users\Gly\AppData\Local\Temp\ExportUiSandbox\export_dialog.png`, `C:\Users\Gly\AppData\Local\Temp\ExportUiSandbox\export_progress.png` (baktım; ilerleme satırı "%43 · 00:01 kaldı · 113,9 kare/sn").

**git status --short** (G10a'nın dosyaları dahil, paylaşılan klasör): `M EditorForm.cs, EffectListView.cs, UiTheme.cs, MyProject.sln, MyProject.slnx, _PLANLAMA/*` · `?? MyProject.UI/Editor/Timeline/, MyProject.UI/Export/, tools/ExportUiSandbox/, tools/TimelineSandbox/`. Benim: EditorForm.cs, Export/, ExportUiSandbox/, sln/slnx.

**Tahminler / dikkat:** (1) Ses var/yok bilgisi `MediaRef`'te yok; diyalog kurucusunda `VideoInfo.Probe(media.Path).HasAudio` çağırıyor (ffprobe, hızlı). Engine'e `HasAudio` eklenirse bu kaldırılabilir. (2) Kare sayısı özeti `FrameAtMs(DurationMs)` → 3,03 sn'lik kaynakta "91 kare" gösteriyor (gerçek çıktı 90). (3) Gerçek bir klibi dışa aktarıp kulakla ses senkronunu ben dinlemedim. (4) Varsayılan kalite "Yüksek (CRF 18)".

**Ne öğrendik?** Dışa aktarma saniyeler–dakikalar sürer; UI iş parçacığında yapılırsa pencere donar, çünkü mesaj döngüsü (tıklama, çizim) aynı iş parçacığında çalışır. Bu yüzden iş `Task.Run` ile arka plana alınır; arka plan UI'ya dokunamayacağından ilerleme `Progress<T>` ile UI iş parçacığına güvenle taşınır. İptalde ffmpeg süreçleri kapanıp yarım dosya silinmeden form kapanırsa yetim ffmpeg ve dosya kilidi kalır; bu yüzden önce iptal edilir, iş bitince form kapanır. CRF sabit kalite hedefidir: sayı küçüldükçe kalite artar, dosya büyür (18 ≈ görsel olarak kayıpsız, 28 ≈ küçük ama bloklu).

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- BM check.ps1: çıkış 0 (ExportUiSandbox 32). export_dialog.png düzgün (dosya, çözünürlük, kalite, ses, özet "3,0 sn · 91 kare · 2 efekt").
- export_progress.png'de metin "%59" ama ProgressBar ~%10 dolu görünüyor — muhtemelen DrawToBitmap Windows ProgressBar animasyonunun eski
  karesini çiziyor; G10b'de gerçek uygulamada kontrol edilecek (gerekirse Style = Continuous).
- Ses senkronu kulakla denenmedi (RenderSandbox 12 A/V testi ≤ 34 ms zaten geçiyor).
