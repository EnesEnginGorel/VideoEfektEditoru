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
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G19-b)
