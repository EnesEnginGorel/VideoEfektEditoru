# G77 · Müzik yapısı (giriş / yükseliş / drop / bölümler) + kesmeleri vuruşa hizala (Dalga T2a)

| Alan | Değer |
|---|---|
| Faz / Gün | Dalga T2a (elle edit yardımcıları, motor), 2026-12-08 |
| Bağımlılık | T1 (G74 + G75) commit'li |
| Tahmini boyut | orta |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Önce oku
1. C:\Proje\_PLANLAMA\GOREVLER\_DALGA_T2a_ORTAK.txt (ortak kurallar + BAĞLAM KURALI + dosya sahipliği). Senin satırın: "G77".
2. C:\Proje\CLAUDE.md. docs\ANALIZ.md (vuruş, sessizlik, LUFS, düzey zarfları `levels`).
3. MyProject.Video\Analysis\AudioAnalyzer.cs (Grep -n "Levels\|Version\|Analyze(" + bölge bölge), AnalysisTypes.cs (tamamı), MyProject.Engine\Analysis\MediaAnalysis.cs (tamamı), AnalysisCache.cs (yalnız yazma/okuma bölümü).
4. tools\Shared\SynthMusic.cs (8 senaryo; `drop_150` sessiz giriş + riser + drop) ve tools\VideoSandbox\Program.G73.cs (puanlama kalıbı: doğru listeye karşı ölçme).
5. IntentCommands.cs'te `alignToBeats` (Grep -n "alignToBeats") — yeni komut aynı kalıpla (vuruşları önbellekten okur, uyarı biçimi, tek geri al).
Aynı anda G76 (SFX, Engine\Audio\Sfx + Commands) çalışıyor; onun dosyalarına dokunma.

## Görev — neden
Edit yapan kişi müziğin yapısına göre keser: sakin girişte yavaş planlar, yükselişte hızlanan kesmeler, drop'ta en güçlü an + darbe.
Bugün editör yalnız vuruşları biliyor. (A) müziğin bölümlerini ve drop'larını buluyoruz ve işaret olarak gösterilebilir hale getiriyoruz;
(B) kullanıcının elle yaptığı kesmeleri tek komutla en yakın vuruşa oturtuyoruz (dış LLM ölçümü: TikTok edit'lerinde kesmelerin %75–95'i bir müzik olayına 80 ms içinde oturuyor).

## A. Müzik yapısı — YENİ MyProject.Video\Analysis\MusicStructure.cs (saf C#, belirlenimli)
- Girdi: mevcut analizin düzey zarfları (`levels`: full/bass/mid/high, 10 ms) + vuruşlar/BPM + onset'ler. Ses yeniden çözülmez.
- Çıktı: `sections: [{startMs, endMs, kind, energy}]` (kind: intro, build, drop, break, outro, verse — en az intro/build/drop/break) ve `drops: [{atMs, strength}]`.
  Yöntem önerisi: ölçü (4 vuruş) başına enerji + bas oranı + onset yoğunluğu → yenilik (novelty) eğrisi → sınırlar ölçü başına oturtulur; drop = uzun yükselişten / sessizlikten sonra
  enerji ve bas'ın ani sıçradığı ölçü başı. Yorumlarda "grafikte ne arıyoruz" anlat.
- AudioAnalyzer sonucuna eklenir, MediaAnalysis/AnalysisCache yazar ve okur; `AudioAnalyzer.Version` 4 → 5 (yorum: "5: G77 — bölümler ve drop'lar").
- vfxcli: `vfxcli structure <video|proje> [--json] [--add-markers]` (işaretler: "drop", "yükseliş" … tek Batch, `setMarker`/`addMarker` kalıbıyla). Mevcut `analyze` özetine bölüm sayısı + ilk drop anı.

## B. Doğru cevap — tools\Shared\SynthMusic.cs'e EKLE
- Her senaryoya doğru bölüm listesi ve drop anları (üretici zaten biliyor: ör. drop_150 → intro 0–8000, build 8000–12000, drop 12000…). En az 3 senaryoda bölüm değişimi olmalı;
  gerekiyorsa 1–2 yeni senaryo EKLE (ör. `yapi_128`: 8 ölçü giriş → 8 ölçü yükseliş → drop → 8 ölçü kırılma → ikinci drop). Var olan senaryoların örnekleri DEĞİŞMEZ (G73 kontrolleri aynen geçmeli).

## C. Kesmeleri vuruşa hizala — niyet komutu `snapCutsToBeats {track?, ids?, maxShiftMs? (vars. 120), media?}`
- Bir video izindeki her KESME (bitişik iki klibin sınırı) en yakın vuruşa taşınır: soldaki klibin outMs'i, sağdakinin inMs + startMs'i aynı Δ ile (izde boşluk ya da bindirme oluşmaz;
  klip hızı varsa kaynak Δ = proje Δ × hız). Kaynakta yeterli malzeme (tutamak) yoksa o kesme taşınmaz + uyarı. Kesmeye bağlı geçiş kesmeyle birlikte kayar.
- maxShiftMs'ten uzak kesme yerinde kalır + uyarı; tek geri al adımı; kilitli izde TRACK_LOCKED. Vuruşlar analiz önbelleğinden (yoksa alignToBeats'teki hata ve ipucu).

## D. Kanıt
- YENİ tools\VideoSandbox\Program.G77.cs: her senaryoda bölüm sınırları doğru listeye karşı (±1 ölçü) — isabet/kaçan/uydurma tablosu; drop anı ±1 vuruş (drop_150 ve yeni senaryo zorunlu GEÇTİ);
  piyano_davulsuz ve gurultulu'da uydurma drop yok ya da düşük strength (BİLGİ + eşik). Belirlenimlilik (aynı WAV → aynı yapı). G73 kontrolleri aynen GEÇTİ.
- YENİ tools\EngineSandbox\Program.G77.cs: snapCutsToBeats — 3 kesmeli proje + bilinen vuruşlar → kesmeler vuruşta (±1 kare), izde boşluk/bindirme yok, toplam süre aynı,
  geçiş kesmeyle kaydı, tek Ctrl+Z eski hale (belge bayt bayt), tutamaksız kesme taşınmadı + uyarı, maxShiftMs dışı kaldı + uyarı; bilerek-boz: analiz yok → anlaşılır hata.
  `structure --add-markers` → işaretler doğru anlarda, tek Batch.
- Davranış korunur: VideoSandbox, EngineSandbox, McpSandbox, TimelineSandbox aynen GEÇTİ.

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata, yeni uyarı yok
- [ ] D'deki kontroller GEÇTİ; listelenen sandbox'lar aynen GEÇTİ
- [ ] docs\ANALIZ.md (bölümler/drop, yöntem + ölçülen doğruluk tablosu), VFXCLI.md (structure), PROJE_BICIMI.md gerekiyorsa
- [ ] Raporda motor↔arayüz eşleme listesi ("arayüz T2b'de": zaman çizgisinde bölüm şeridi, "Kesmeleri vuruşa hizala" düğmesi)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, maddeler ✅/❌, doğruluk tablosu, sandbox özetleri, `git status --short`,
sorunlar/tahminler, öğrenciye 3–6 cümlelik "Ne öğrendik?" (müziğin "enerji eğrisi" ve drop'un sayısal izi).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İnceleme: G73 sayıları değişmedi mi (senaryo örnekleri aynı), Version 5 önbelleği yeniliyor mu, snapCutsToBeats hızlı klipte doğru Δ mı, geçiş kayması.
- T2b: zaman çizgisinde bölüm şeridi (renkli bantlar) + drop işareti + "Kesmeleri vuruşa hizala" düğmesi.

---

## WORKER RAPORU
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G77-b)
