# SESSION LOG

> Her oturumun kısa kaydı, en yenisi en üstte. Format: tarih · kim · ne yapıldı · kararlar · sıradaki adım.
> Kim: **BM** = başmühendis (Opus), **W** = worker (Sonnet), **Ö** = öğrenci.

---

## 2026-10-21 · BM · Oturum 1b — Kayıt kararı + VFX Factory mesajı

- **K-009:** Kılavuz Madde 3/7 kısıtı kaldırıldı. Kullanıcı kendi hesabını açabilir, Admin de eklemeye devam eder. S-001 kapandı, G01 açıldı.
- Kardeş proje **VFX Factory**'nin başmühendisinden mesaj geldi ve işlendi:
  K-010 (ortak zarf standardı, `uEnv`, tepe 33–67 ms), K-011 (ışık overlay'leri siyah zemin + add/screen, alfasız),
  K-012 (köprü Faz 2–3, yalnız kendi materyalimiz), K-013 (süreç hafif, sayılı hedefler, worker _PLANLAMA okumaz).
  F-011 (önizleme kartları), F-012 (köprü), F-013 (overlay paketi ticari fikri). S-006 belirlenimlilik. ARASTIRMA §5 dersler.
- `PackItems.Intensity` sütunu eklendi (ortak paket şemasına hazırlık).
- Görev şablonu sadeleşti: kurallar promptun içinde, belge okutma yok, "Hedef değerler" bölümü eklendi.

**Sıradaki adım:** ilk commit → G01, G02, G04 promptları (üçü bağımsız).

## 2026-10-21 · BM · Oturum 1 — Planlama ve spike

**Yapılanlar**
- Öğrencinin fikri ve 2 haftalık kapsamı değerlendirildi: çekirdek demo sığar, paket/zaman çizgisi sıkışık.
- Mevcut proje incelendi: WinForms + .NET Framework 4.8 + SQL Server, katmanlı (Entities/Helpers/DAL/BLL/UI),
  rol tabanlı, audit log, şifre politikası. Kodda "Kılavuz Madde N" atıfları var.
- `C:\Proje` git deposu yapıldı (`main`), `.gitignore` eklendi (şifre listesi, SentEmails, videolar dışarıda). **Henüz commit yok.**
- Spike (B-001): net48 + SkiaSharp 3.116.1 + ffmpeg pipe ile shake/RGB kayma/flash/vinyet uygulanmış mp4 üretildi.
  480p ≈ 10 ms/kare, 1080p ≈ 100 ms/kare. net48 BOM tuzağı bulundu ve çözüldü.
- `_PLANLAMA/` oluşturuldu: README, BASMUHENDIS, FIKIRLER, ARASTIRMA, YOL_HARITASI, SESSION_LOG, GOREVLER/_SABLON, deneme_kodu.

**Kararlar:** K-001 … K-008 (BASMUHENDIS §6). En önemlisi K-005: efekt = SkSL + JSON parametre şeması.

**Öğrencinin eklediği fikirler:** kullanıcının kendi GLSL efekti (F-003), hazır kütüphane (F-005, yan proje dahil),
SFX (F-006), efekti yeşil ekrana/objeye pişirip saklama (F-004), CapCut/Alight Motion karşılaştırması, açık kaynak inceleme.

**Açık:** S-001 kayıt formu kılavuza (Madde 3, 7: kullanıcıyı yalnızca Admin oluşturur) aykırı olabilir → hocaya sorulacak.

**Sıradaki adım:** Öğrenci "başlayalım" deyince → ilk commit, sonra BM G02 (tablolar + entities) ve G04 (video katmanı)
promptlarını yazar. Bu ikisi birbirinden bağımsız; paralel iki worker sohbetine verilebilir.
