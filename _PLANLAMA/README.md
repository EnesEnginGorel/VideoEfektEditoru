# _PLANLAMA — Mühendislik Not Defteri

Bu klasör projenin **beyni**: kararlar, fikirler, araştırma, yol haritası, görev promptları ve oturum günlüğü.
Uygulamanın kodu değildir; derlenmez, çalışmaz.

> ⚠️ **Hocaya teslimden önce bu klasör silinecek.**
> Git geçmişinde de kalmasını istemiyorsan teslim için temiz bir kopya al
> (ör. `git archive` ile zip ya da klasörü silip yeni bir depo). Bkz. YOL_HARITASI.md → "Teslim kontrol listesi".

## Dosyalar

| Dosya | Ne işe yarar | Kim yazar |
|---|---|---|
| [BASMUHENDIS.md](BASMUHENDIS.md) | Mimari, kurallar, alınmış kararlar, açık sorular. **Tek doğru kaynak.** | Başmühendis |
| [YOL_HARITASI.md](YOL_HARITASI.md) | Fazlar, görev listesi ve durumları, teslim kontrol listesi | Başmühendis |
| [RISKLER.md](RISKLER.md) | Önceden bilinen sorunlar (açık kaynak editörlerin dersleri + spike'lar) ve önlemleri | Başmühendis |
| [KATALOG.md](KATALOG.md) | Tüm efekt ve editör aracı adayları (CapCut/AE/Resolve'daki karşılıklarıyla), teknik tür ve taş ataması | Başmühendis |
| [ACIK_KAYNAKLAR.md](ACIK_KAYNAKLAR.md) | **Alınabilecek açık kaynak efektler/kodlar** (lisans doğrulanmış, görev ve durum sütunlu) + alınmayacaklar | Başmühendis |
| [FIKIRLER.md](FIKIRLER.md) | Ürün fikirleri, "ileride" havuzu | Herkes (öğrenci + başmühendis) |
| [ARASTIRMA.md](ARASTIRMA.md) | İncelenecek açık kaynaklar, efekt kütüphaneleri, teknik bulgular | Başmühendis / araştırma görevleri |
| [SESSION_LOG.md](SESSION_LOG.md) | Her oturumun kısa kaydı (ne yapıldı, ne kaldı) | Her oturum sonunda |
| [YENI_OTURUM_PROMPTU.md](YENI_OTURUM_PROMPTU.md) | Yeni başmühendis (Opus) sohbetine yapıştırılacak devir promptu | Başmühendis |
| [GOREVLER/](GOREVLER/) | Worker'a (Sonnet) verilecek görev promptları + worker raporları | Başmühendis yazar, worker raporu ekler |
| [deneme_kodu/](deneme_kodu/) | Fikir kanıtı (spike) kodları; referans içindir, projeye kopyalanmaz | Başmühendis |

## Çalışma düzeni (kısa)

1. **Başmühendis oturumu** (Opus): planlar, görev promptunu `GOREVLER/Gxx_*.md` olarak yazar.
2. **Öğrenci**, yeni bir sohbet açar ve görev dosyasının "PROMPT" bölümünü **Sonnet**'e (worker) verir.
3. **Worker** işi yapar, aynı dosyanın sonundaki "WORKER RAPORU" bölümünü doldurur.
4. **Başmühendis** raporu ve kodu inceler → onay / düzeltme görevi → YOL_HARITASI ve SESSION_LOG güncellenir.

Ayrıntılar: BASMUHENDIS.md → "Çalışma modeli".
