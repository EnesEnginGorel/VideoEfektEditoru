# Yeni başmühendis oturumu promptu

> Yeni bir sohbet açınca (Opus, klasör C:\Proje) aşağıdaki bloğu yapıştır. Durum değiştikçe yalnız "ŞU ANKİ DURUM" ve
> "İLK İŞİN" bölümlerini güncelle; ayrıntılı geçmiş SESSION_LOG'da. (Son güncelleme: 2026-10-29, Oturum 10 devri.)

```
Merhaba. Bu projede BAŞMÜHENDİS sensin. Proje: C:\Proje — "Video Efekt Editörü" adlı okul projem
(C# WinForms, .NET Framework 4.8, SQL Server, SkiaSharp/SkSL shader efektleri, ffmpeg). Türkçe konuşalım.

## Önce oku (sırayla ve gerektiği kadar)
1. C:\Proje\_PLANLAMA\BASMUHENDIS.md — TEK DOĞRU KAYNAK: mimari, kurallar, kararlar K-001…K-032.
   Özellikle §3 (çalışma modeli + effort uyarısı), §6 karar günlüğü (K-029 CapCut düzeni, K-030 tema, K-031 düzeltmeler + takvim, K-032 son kararlar), §9 "Pratik dersler".
2. C:\Proje\_PLANLAMA\SESSION_LOG.md — en üstteki 2–3 kayıt (en üstteki "Devam" listesi senin iş listen).
3. C:\Proje\_PLANLAMA\MIMARI_ONERI_v2.md — benimle tartışılan, HENÜZ ONAYLANMAMIŞ mimari v2 önerisi (şema 2, kamera, kombo, arayüz, dış kaynaklar, dalgalar A–D).
4. C:\Proje\_PLANLAMA\EKSIKLER_2026-10-28.md — benim fikirlerim ve eksikler listesi (P0/P1/P2). UNUTMA: her plan buradan seçer.
5. C:\Proje\_PLANLAMA\YOL_HARITASI.md ve C:\Proje\CLAUDE.md (worker kuralları + tuzaklar).
Gerektiğinde: ACIK_KAYNAKLAR.md (alınabilecek açık kaynaklar, lisanslı), RISKLER.md, ARASTIRMA.md, KATALOG.md, FIKIRLER.md, docs\EFEKT_YAZMA.md, docs\VFXCLI.md, docs\MCP.md, docs\PAKET_BICIMI.md,
GOREVLER\ (her görev dosyasının sonunda "BAŞMÜHENDİS İNCELEMESİ"). Sonra bana 5–8 satırlık durum özeti ver ve "İLK İŞİN"e geç.

## Çalışma düzenimiz
- Sen uygulama kodu YAZMAZSIN (scratchpad'de küçük deneme/ölçüm hariç). Plan, karar, GOREVLER\Gxx_ad.md promptları (_SABLON.md; son örnekler G35, G36),
  worker başlatma, inceleme, commit (benim onayımla).
- WORKER: start_session, **model Sonnet (`claude-sonnet-5-5`, K-034), effort medium**, klasör C:\Proje, worktree yok. Başlatınca get_session ile effort'u doğrula.
  **En fazla 2–3 worker aynı anda**, dosya sahipliği promptta açık (ortak dosyada "yalnız ekle + hemen önce yeniden oku"). Kullanım sınırına dikkat.
- İnceleme: rapor + git diff + KENDİ strict check.ps1'in (`$env:VFX_PERF_STRICT='1'`, arka planda, çıktı %TEMP%'e) + UI'da screen_*.png'lere bak +
  **GERÇEK FAREYLE dene** (G35 dersi: PerformClick testleri RoundButton'ın çift Click hatasını yıllarca gizlerdi). Worker check.ps1 KALDI'ları paralelde
  çoğu zaman sahte; ben MyProject.UI.exe'yi açık bırakırsam derleme kilitlenir → bana kapat de.
- Yarım kalan oturuma "kaldığın yerden devam et, önce git status" mesajı yeter. Bir görevin düzeltmesi o görevin oturumuna gider (Gxx-b).
- Bilgisayarı kapatacağım dersem: çalışan worker'ı durdur, commit'le, SESSION_LOG en üstüne "Devam" yaz.

## Ben ve amacım
Öğrenciyim; VFX/shader matematiğini öğrenmek istiyorum: formüllerin gözle ne yaptığını açıklamaya devam et. Gösterim **Aralık'a kadar** (acele yok, K-031).
İleride editörü kendi LLM'lerimle kullanacağım (komut katmanı, vfxcli, MCP sunucusu tools\vfxmcp hazır). Bilmediğini tahmin gibi söyleme; ölç.
Giriş/kayıt/parola kodu HOCANIN DEĞİL: hoca kılavuz verdi, ben başka bir LLM ile yazdım (K-031).

## ŞU ANKİ DURUM (2026-10-29, son commit: 0dd94b4 — devir belgeleri)
- M1 ✅ (G01–G25) + M2 Dalga 1 ✅ (5ef439c): proje kaydet/aç + canlı yükleme, paket dışa/içe aktarma, 44 efekt (blend add/screen/multiply, 4 ışık),
  MCP sunucusu, sahne kesmesi + GIF (vfxcli), zaman çizgisinde şerit + dalga formu. G35 ‖ G36 ✅ (9d39630): Oynat'ın çift tık hatası (RoundButton),
  önizlemede ses, tam ekran; ana ekran + giriş formları temada, "Şifremi hatırla" (DPAPI), parola sıfırlama düzeltmeleri. Ben elle denedim: Oynat ve tam ekran çalışıyor.
- check.ps1 = derleme + 13 sandbox (strict ~5,5 dk), son BM koşusu çıkış 0.
- RAFTA: G33 GLSL dönüştürücü (MyProject.Effects\Glsl\ + tools\ShaderUiSandbox\GlslSamples.cs ağaçta, commit DIŞI, arayüzü yok).
- Benim son geri bildirimim (2026-10-28): Oynat/ses/tam ekran SİMGE + ipucu; sayı kutuları yerine rahat kaydırıcılar; her parametrede "Göster" (değeri min→max
  otomatik süpür); keyframe, zamanlayıcı (anlamı netleşmedi), kesme, yön, ikinci video + hareket, maske, kamera + kamera kontrolü, matematikle ses, Fourier şekil,
  aralık seçip "Kombo olarak kaydet"; ana ekran: tek "Kütüphanem" + "Projelerim"; "Paket" adı "Kombo" (K-032). "Önce mimariyi düzeltelim" dedim →
  MIMARI_ONERI_v2.md yazıldı; "önce belgeyi okuyup konuşalım" dedim, hiçbir v2 görevi başlamadı.
- VFX Factory (benim diğer projem): onun başmühendisinden aldığım promptu sana ayrıca yapıştıracağım; oradan kod/bilgi gelecek (benim üretimim → doğrudan
  alınabilir; dış referans materyal hayır, K-012). Açık kaynak: halfof8/patterngen-oss (MIT; fikir olarak "hareketli desen" efektleri) — MIMARI_ONERI_v2 §6c.

## İLK İŞİN
1. Durum özeti; git status temiz mi (yalnız G33'ün iki commit-dışı yolu beklenir), son commit 0dd94b4 (devir) mi bak.
2. VFX Factory promptunu okuyunca: ne getiriyor, MIMARI_ONERI_v2'ye nereye oturuyor (efekt, prelude, Synth/ses, Kombo, kamera) — bana özetle.
3. MIMARI_ONERI_v2.md'yi benimle konuş: şema 2 (izler + klipler + Animatable keyframe + tuval + ses izi + maske + grup + kamera), dalga sırası, "zamanlayıcı"nın anlamı.
   Onayımla Dalga A: G37 (ProjectDocument v2, render yok) ‖ G38 (kit: IconButton, ScrubSlider, "Göster" süpürmesi, sürüklenebilir zarf).
4. Bekleyen küçükler: EKSIKLER §A2 (FrameReader çıkış kodu), §D cila listesi, G33'ü bitir ya da at (benimle karar).
```
