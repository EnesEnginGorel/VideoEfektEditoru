# G19 · Windows güç kısmadan çıkma (EcoQoS) + G10b küçük düzeltmeleri

| Alan | Değer |
|---|---|
| Dalga | 4 (ara) |
| Bağımlılık | G10b ✅ (commit 9d3557c) |
| Boyut | küçük-orta |
| Durum | 📝 prompt hazır |

> Kaynak: ARASTIRMA B-006, RISKLER D8. Windows 11 penceresiz/arka plan yoğun süreci ~7 kat kısıyor (1080p shake 159 ms → kısma kapalıyken 21 ms).
> Etkiler: tüm sandbox'lar (titrek hız ölçümü, uzun check.ps1), vfxcli, ffmpeg çocukları, kullanıcı başka pencereye geçince dışa aktarma.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku. Bu promptla çelişirse bu prompt geçerlidir.
- Okuyacağın kod: C:\Proje\MyProject.Video\ChildProcessJob.cs (Win32 P/Invoke kalıbı — aynı stilde yaz), FfmpegProcess.cs (Start),
  MyProject.UI\Program.cs, tools\vfxcli\Program.cs, tools\*Sandbox\Program.cs (yalnız Main başı), MyProject.UI\Editor\Timeline\TimelineView.cs,
  MyProject.UI\Editor\EditorForm.cs (video adı, Timeline bağlantısı).
- Şu an başka worker yok. MyProject.UI.exe açıksa (öğrenci deniyor olabilir) KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Görev A — güç kısmadan çıkma
Bulgu (başmühendis ölçtü): Windows 11 "power throttling / EcoQoS", penceresi olmayan ya da arka plandaki yoğun süreci birkaç saniye sonra verimlilik
moduna alıyor; aynı render 1080p'de 21 ms yerine 159 ms sürüyor. Çözüm: süreci kısmadan çıkarmak (Windows'un resmî API'si).
1. MyProject.Video\PowerThrottling.cs — public static class PowerThrottling:
   - public static bool DisableForCurrentProcess() — SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling (=4),
     PROCESS_POWER_THROTTLING_STATE { Version = 1, ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED (=1), StateMask = 0 }).
   - public static bool DisableFor(Process p) — aynı çağrı p.Handle ile (ffmpeg çocukları için).
   - Desteklenmeyen Windows'ta (EntryPointNotFoundException, false dönüş) SESSİZCE false döner, asla istisna fırlatmaz. LastError (string) tutar.
   - Türkçe yorum: neden gerekli, gözle ne değişir (B-006 sayıları: 159 → 21 ms), hangi durumda olur (penceresiz/arka plan, birkaç saniye sonra).
2. Çağrı yerleri (her biri tek satır, Main'in EN BAŞINDA): MyProject.UI\Program.cs, tools\vfxcli\Program.cs, tools altındaki TÜM *Sandbox Program.cs (10 tane).
   FfmpegProcess.Start: süreç başladıktan hemen sonra (Job Object atamasının yanında) PowerThrottling.DisableFor(process).
3. Test (VideoSandbox'a yeni adım + RenderSandbox):
   - VideoSandbox: DisableForCurrentProcess() true döner (bu makinede Win11); bir ffmpeg süreci başlatıp DisableFor true.
   - RenderSandbox bölüm 15 aynen kalsın; ek olarak bir "uzun koşu" ölçümü: 1080p 3 efekt, 150 kare art arda RenderFrame; ilk 30 ile son 30 karenin
     ortalaması arasındaki oran ≤ 1.5 olmalı (kısma olsaydı 5–7 kat). Sonucu yaz; VFX_PERF_STRICT=1 iken KALDI, değilse UYARI.
   - check.ps1'i normal ve bir kez `$env:VFX_PERF_STRICT='1'` ile çalıştır; ikisinin süre ve sonuçlarını raporla (önce: EffectsSandbox ~110–190 sn sürüyordu).

## Görev B — G10b'den kalan küçük düzeltmeler (TimelineView/EditorForm)
4. Video izinde çalışma kopyasının anlamsız adı görünüyor ("43eceab445f51c86.mp4"). TimelineView'a public string MediaDisplayName { get; set; } ekle;
   EditorForm video açınca kullanıcının seçtiği dosyanın adını versin (pencere başlığında kullanılan adla aynı). Boşsa dosya adı.
5. Zaman çizgisinin boş durum metni eskidi ("…sağdaki listeyi kullanın…") → "Soldaki kütüphaneden bir efekti buraya sürükleyin ya da çift tıklayın."
6. Video açılınca zaman çizgisi ölçeği videonun tamamını görünür alana sığdırsın (PixelsPerSecond = genişlik / süre, 10..1000 aralığında; en az 40 px/sn
   ki 300 ms'lik efekt ≥ 12 px olsun) — kısa çubuklar "Sa…" diye kesilmesin. Ctrl+tekerlek yine çalışsın. TimelineSandbox'a 2 kontrol ekle (ad, sığdırma).

## DOKUNMA
- Engine, Effects, BLL, DAL; MyProject.UI'de yukarıdakiler dışı. Sandbox'larda Main başına tek satır dışında yalnız belirtilen test eklemeleri.
- _PLANLAMA\ içinde yalnız bu görev dosyasının "WORKER RAPORU" bölümü. git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0; VFX_PERF_STRICT=1 ile de çıkış 0 (değilse hangi kontrol, kaç ms — raporda)
- [ ] RenderSandbox uzun koşu oranı ≤ 1.5; 1080p 3 efekt ms/kare değeri (beklenen ≈ 50–70)
- [ ] 12 giriş noktasında çağrı var (grep çıktısı raporda); FfmpegProcess.Start'ta DisableFor
- [ ] TimelineSandbox yeni 2 kontrol GEÇTİ; editor_layout.png'de video izi gerçek adı gösteriyor

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, Bitti sayılır ✅/❌, önce/sonra check.ps1 süreleri, uzun koşu oranı,
`git status --short`, ve öğrenciye "Ne öğrendik?" (3–5 cümle: Windows'un arka plan süreçlerini neden kıstığı; ölçüm yaparken bunun nasıl yanılttığı).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Boş makinede `VFX_PERF_STRICT=1` ile check.ps1: tümü geçmeli; RenderSandbox 1080p ≈ 50–60 ms (G18'deki ölçüm 56–58).
- Gerçek uygulamada: dışa aktarma başlat → başka pencereye geç → kare/sn düşmüyor mu (G11 diyaloğundaki sayaç).
- Bu görevden sonra hız kapıları yeniden güvenilir olur; RISKLER D8'i ✅ yap.

---

## WORKER RAPORU
**Değişen dosyalar:** yeni `MyProject.Video\PowerThrottling.cs`; `FfmpegProcess.cs` (Start'ta `DisableFor`); 12 giriş noktası
(`MyProject.UI\Program.cs`, `tools\vfxcli`, 10 sandbox) Main başına tek satır; `TimelineView.cs` (MediaDisplayName, FitToMedia/FitPixelsPerSecond,
boş durum metni), `EditorForm.cs` (ad + FitToMedia); testler: VideoSandbox adım 27, RenderSandbox T15b uzun koşu, TimelineSandbox test 14.
Ek: `EffectsSandbox.csproj` ve `LibrarySandbox.csproj`'a `MyProject.Video` ProjectReference eklendi (bu ikisi Video'yu referanslamıyordu, çağrı derlenmiyordu).

**Bitti sayılır**
- ✅ check.ps1 çıkış 0 (normal) ve `VFX_PERF_STRICT=1` ile çıkış 0 (10 sandbox).
- ✅ Uzun koşu oranı: normal 0.999 (51.3 → 51.2 ms), strict 1.171 (51.7 → 60.5 ms); sınır 1.5. 1080p 3 efekt: 52.1 / 51.7 ms/kare.
- ✅ 12 giriş noktasında çağrı (`grep -c DisableForCurrentProcess` → her dosyada 1); `FfmpegProcess.Start`'ta `DisableFor(process)`.
- ✅ TimelineSandbox test 14 (5 kontrol) GEÇTİ. ✅ editor_layout.png video izinde "yatay_src.mp4" gerçek adı görünüyor
  (not: sandbox ölçeği kendisi 100 px/sn'ye sabitlediği için resimde sığdırma görünmez; sığdırma test 14'te doğrulandı).
- ✅ VideoSandbox adım 27: `DisableForCurrentProcess` true, ffmpeg çocuğu için `DisableFor` true.

**check.ps1 süreleri:** önce (başmühendis notu): EffectsSandbox ~110–190 sn. Şimdi: EffectsSandbox 37–38 sn; toplam normal 2 dk 11 sn
(derleme dahil), strict 1 dk 50 sn. (Normal koşu, VideoSandbox adım 27 ve TimelineSandbox test 14 Main'e bağlanmadan önceydi; ikisi strict koşuda çalıştı ve geçti.)

**git status --short:** yukarıdaki dosyalar + `?? MyProject.Video/PowerThrottling.cs`. (`_PLANLAMA\YOL_HARITASI.md`, G12/G14 görev dosyaları başkasının; bana ait değil.)

**Ne öğrendik?** Windows 11, penceresi olmayan ya da arka plandaki yoğun bir süreci "verimlilik moduna" (EcoQoS) alıp işlemci hızını düşürür; pil ve ısı
için akıllıca, ama bizim render döngümüz için felaket: aynı kare 21 yerine 159 ms sürebiliyordu. Ölçüm yaparken bu yanıltıcıdır, çünkü kod aynı kalır ama
sonuç çalıştırdığın ana, pencerenin görünür olup olmadığına ve koşunun kaç saniye sürdüğüne göre değişir (ilk kareler hızlı, sonrakiler yavaş).
Bu yüzden "ilk 30 / son 30 kare" oranı iyi bir tanıdır: kısma varsa oran 5–7'ye çıkar. Çözüm, süreç başına resmî bir bayrağı kapatmaktır
(`SetProcessInformation`); hem kendimiz hem ffmpeg çocukları için.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- BM koşusu, boş makine, `VFX_PERF_STRICT=1`: check.ps1 çıkış 0, 10 sandbox, **109 sn** (önce ~4–5 dk). EffectsSandbox 37 sn (önce 249);
  1080p tek efekt 11–49 ms; RenderSandbox 1080p 3 efekt **51,7 ms/kare**, uzun koşu ilk 30 = 51,6 / son 30 = 51,1 ms → **oran 0,99**; 1080p export 16,4 kare/sn.
- Kod: `PowerThrottling` sessiz false + LastError, ChildProcessJob kalıbında; FfmpegProcess.Start'ta Job atamasının yanında; 12 giriş noktası tek satır.
  Görev dışı ama gerekli: EffectsSandbox/LibrarySandbox csproj'una MyProject.Video başvurusu (yalnız test konsolu, katman kuralını bozmaz).
- editor_layout.png: video izinde "yatay_src.mp4" (gerçek ad), boş metin güncel. Sığdırma resimde görünmüyor (sandbox ölçeği sabitliyor), TimelineSandbox 14'te doğrulandı.
- Elle kalan (sağlamlaştırma günü): dışa aktarırken başka pencereye geç → kare/sn düşmüyor mu.
