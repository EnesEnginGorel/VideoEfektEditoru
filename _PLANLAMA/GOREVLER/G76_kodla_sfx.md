# G76 · Kodla ses efekti (SFX) üretici + iki küçük düzeltme (Dalga T2a)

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
1. C:\Proje\_PLANLAMA\GOREVLER\_DALGA_T2a_ORTAK.txt (ortak kurallar + BAĞLAM KURALI + dosya sahipliği). Senin satırın: "G76".
2. C:\Proje\CLAUDE.md (belirlenimlilik, System.Random yasağı, InvariantCulture, tampon yeniden kullanımı).
3. MyProject.Engine\Audio\IAudioSource.cs (tamamı), AudioMixer.cs (yalnız medya açma bölümü: Grep -n "Open("), MyProject.Engine\Model\ProjectModel.cs (MediaRef: Grep -n "class MediaRef" ± 60).
4. Bir komut ailesi örneği: CommandRegistry.Generator.cs + GeneratorCommands.cs (yeni komut nasıl kaydedilir, argüman şeması, hata biçimi, geri al).
5. tools\Shared\SynthMusic.cs (G73: tohumlu üreteç, kick/snare/riser sentez kalıbı, WriteWav) — kalıbı ürün koduna taşıyacaksın (test yardımcısı ürün kodundan çağrılmaz).
Aynı anda G77 (müzik yapısı, Video\Analysis + Intent komutları) çalışıyor; onun dosyalarına dokunma.

## Görev — neden
Edit'lerde geçişlerde ve darbelerde "whoosh", "darbe", "yükseliş" sesleri var; kullanıcılar bunları telifli kitaplıklardan arıyor. Bizim sesleri KODLA,
tohumdan üretiyoruz: telifsiz, sonsuz çeşit, belirlenimli, telefona taşınabilir (saf C#). Öğrenci formülleri öğreniyor: her sesin yorumunda
"kulağa ne gibi gelir ve hangi matematik bunu yapar" yaz (ör. "gürültüyü bant geçiren süzgeçten geçirip süzgecin frekansını 300→6000 Hz süpürünce rüzgârın geçişi gibi duyulur").

## A. Ses üretici — YENİ MyProject.Engine\Audio\Sfx\
- `SfxLibrary`: tür kataloğu (kod, ad, açıklama, parametreler: ad/aralık/varsayılan, varsayılan süre) + `float[] Render(string kind, IDictionary<string,double> params, int seed, int sampleRate = 48000)` → stereo (L,R iç içe).
- En az 8 tür: `whoosh` (süpürülen bant geçiren gürültü + sol→sağ kaydırma), `impact` (alçak sinüs gümlemesi 60→35 Hz + gürültü vuruşu), `riser` (yükselen gürültü + yükselen ton, sonda en yüksek),
  `downlifter` (tersi), `bassdrop` (808 tarzı aşağı kayan bas), `glitch` (kısa kesik tekrarlar + bit azaltma), `shutter` (fotoğraf deklanşörü tıkı), `swoosh_rev` (ters ses hissi: sessizden yükselip ani kesilen).
  Ortak parametreler: durationMs, pitch (yarım ton kaydırma), tone (karanlık↔parlak), intensity, pan; tohum çeşitlilik verir.
- Kendi tohumlu üretecin (xorshift); kanal başına tepe ≤ −1 dBFS (sınırlayıcı), başında ve sonunda tık yok (5 ms yumuşak kenar).

## B. Projeye ekleme
- Komut `addSfx {kind, atMs, params?, seed?, volume?, track?}`: sesi üretir → çalışma klasöründe/önbellekte WAV (ad = tür+parametre+tohum karması; varsa yeniden üretmez)
  → `addMedia` (audio) + `addClip` ses izine (yoksa açar) — TEK Batch, tek geri al adımı. Medyaya isteğe bağlı `synth: {kind, params, seed}` alanı yazılır
  (dosya silinirse/başka makinede yeniden üretmek için). IAudioSource.cs'te kanca: `synth` alanı olan medyanın dosyası yoksa SfxLibrary ile yeniden üret, sonra aç.
- Niyet komutu `placeSfxOnCuts {kind, on: "cuts"|"transitions"|"markers"|"beats", every?, offsetMs?, params?, seed?, volume?}`: her kesme/geçiş/işaret/vuruşa bir SFX;
  tohum her yerde `seed + i` (aynı ses tekrar etmesin). whoosh geçişin ortasına, impact kesmenin tam anına, riser kesmeden ÖNCE bitecek şekilde (süresi kadar önce) konur.
- Sorgu `listSfx` (katalog) + vfxcli `sfx` alt komutu: `vfxcli sfx list` · `vfxcli sfx render <tür> --out x.wav [--seed N] [--param ad=değer]` (öğrenci dinlesin).
- vfxmcp'ye `list_sfx` aracı EKLE (mevcut araç kalıbıyla).

## C. İki küçük düzeltme (dış LLM geri bildirimi + BM bulgusu)
1. EffectCommands.cs `CheckInsideMedia`: sınır ana medyanın süresi değil **proje (zaman çizgisi) süresi** olsun (son klip/üretici/yazının sonu; boş projede eski davranış).
   Hata metni yeni sınırı söyler. Test: 3 sn video + sonrasında 5 sn üretici → 6000 ms'ye efekt konabiliyor; zaman çizgisi dışına (> son) hâlâ hata.
2. `vfxcli check-effect <geçiş ya da üretici .sksl>` yığın izi basıyor ("Variable was not found for name: 'image'"). Geçiş/üretici dosyasını tanı: ya doğru yoldan dene (geçiş için iki kaynak, üretici için kaynaksız)
   ya da anlaşılır hata ver ("bu bir geçiş dosyası; geçişler için ... kullanın") — yığın izi stdout/stderr'e düşmesin.

## D. Kanıt — YENİ tools\EngineSandbox\Program.G76.cs (GEÇTİ/KALDI)
1. Her tür: üretildi, uzunluk = durationMs × 48 kHz (±1 örnek), tepe ≤ −1 dBFS, ilk/son 5 ms'de tık yok, NaN yok.
2. Belirlenimlilik: aynı tür + param + tohum iki kez → bayt bayt aynı; farklı tohum → farklı.
3. Türün imzası (ses doğru şeyi yapıyor mu): whoosh'ta spektral merkez zamanla artıyor ve L/R dengesi soldan sağa geçiyor; impact'te en yüksek enerji ilk 30 ms'de ve 200 Hz altında;
   riser'da RMS son çeyrekte ilk çeyreğin ≥ 4 katı; downlifter'da tersi; bassdrop'ta baskın frekans zamanla düşüyor.
4. addSfx: tek geri al adımı; proje kaydı + yeniden yükleme; WAV silinince render yeniden üretip aynı sesi karıştırıyor (karışım karmaşası aynı).
5. placeSfxOnCuts: 3 kesmeli projede 3 SFX, doğru anlarda (riser bitişi kesmede ±1 kare), tohumlar farklı.
6. Dışa aktarma: SFX'li projenin mixdown'ında SFX anında enerji artışı var (AudioMixdown).
7. C-1 ve C-2 testleri; bilerek-boz: bilinmeyen tür → "bunu mu demek istediniz" ipucu; aralık dışı param → aralığı söyleyen hata.
- Davranış korunur: EngineSandbox (hepsi), RenderSandbox, McpSandbox, VideoSandbox aynen GEÇTİ. Türlerin WAV'larını %TEMP%\G76\ altına yaz (öğrenci dinleyecek).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata, yeni uyarı yok
- [ ] D 1–7 GEÇTİ; listelenen sandbox'lar aynen GEÇTİ
- [ ] docs\VFXCLI.md (sfx), PROJE_BICIMI.md (synth alanı), MCP.md (list_sfx) eklendi
- [ ] Raporda motor↔arayüz eşleme listesi ("arayüz T2b'de")

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, maddeler ✅/❌, sandbox özetleri, `git status --short`, %TEMP%\G76 WAV listesi,
sorunlar/tahminler, öğrenciye 3–6 cümlelik "Ne öğrendik?" (bir sesin matematiği: gürültü + süzgeç + zarf).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İnceleme: saf C# mı (ffmpeg yok), tohum disiplini, IAudioSource kancası eş zamanlılıkta güvenli mi (aynı WAV'ı iki iş parçacığı yazmasın: .part + taşı), CheckInsideMedia değişikliği eski testleri bozmadı mı.
- T2b (öğrenci başında): editörde "Ses efekti ▾" düğmesi + önizleyerek dinleme + "kesmelere ses koy".

---

## WORKER RAPORU
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G76-b)
