# YOL HARİTASI

> Fazlar, görevler ve durumları. Görev promptları `GOREVLER/` altındadır.
> Durumlar: ⬜ yazılmadı · 📝 prompt hazır · 🔨 worker'da · 🔎 incelemede · ✅ onaylandı · 🔁 düzeltme gerekiyor · ⏸ beklemede
> Son güncelleme: 2026-10-21

---

## Faz 0 · Planlama ✅ (2026-10-21)
- [x] Mevcut sistemi incele (WinForms, net48, SQL Server, katmanlı)
- [x] Video + SkSL hattı spike'ı (B-001) — çalışıyor
- [x] Git deposu, `.gitignore`
- [x] `_PLANLAMA/` belgeleri

---

## Faz 1 · İlk teslim (hedef: 2026-11-04)

**Demo akışı:** giriş → video aç → "Darbe" preseti oluştur (shake + flash) → videoya uygula → kaydet →
preset listesinden düzenle/sil → paket oluştur ve videoda bir saniyeye bırak → (bonus) kısa klibi dışa aktar.

**Kritik yol:** G02 → G03 → G05 → G06 → G07 → G08. Bunlar biterse hocaya gösterilecek "CRUD + çalışan efekt" hazırdır.
G09–G11 artı puan; G12 sunum.

| Görev | Gün | Konu | Bağımlı | Durum |
|---|---|---|---|---|
| G01 | 1 | **Kayıt formu** (K-009): `RegisterForm` + `UserService.RegisterAsync`, LoginForm'da "Hesap oluştur" bağlantısı; Admin'in `CreateUserForm`'u aynen kalır; Madde 3/7 yorumları güncellenir | — | ⬜ |
| G02 | 1 | Efekt tabloları SQL + Entities (`EffectDefinition`, `EffectPreset`, `Pack`, `PackItem`) + 3 yerleşik efekt seed'i | — | ⬜ |
| G03 | 2 | DAL + BLL: `EffectDefinitionRepository`, `EffectPresetRepository`, servisler (sahiplik, doğrulama, audit) | G02 | ⬜ |
| G04 | 3 | `MyProject.Video`: `VideoInfo` (ffprobe), `FrameReader`, `FrameWriter` + konsol/test doğrulaması | — | ⬜ |
| G05 | 3–4 | `MyProject.Effects`: şema okuma, SkSL derleme, uniform doldurma, **zarf hesabı → `uEnv`** (K-010), `EffectChain` (zaman aralığına göre aktif efektler) + PNG üzerinde test + **belirlenimlilik testi** (aynı girdi → aynı ham kare özeti, S-006) | — | ⬜ |
| G06 | 4–5 | `EditorForm`: video aç, `SKControl` önizleme, oynat/durdur, zaman kaydırıcısı (480p, arka plan thread) | G04, G05 | ⬜ |
| G07 | 6–7 | Şemadan **otomatik parametre kaydırıcıları**, canlı önizleme; shake / flash / RGB kayma shader'ları + formül açıklamaları | G05, G06 | ⬜ |
| G08 | 8–10 | **Preset CRUD ekranı** (liste, ekle, düzenle, sil, uygula, arama) — hocanın asıl göreceği kısım. Bonus: hareketli önizleme kartları (F-011) | G03, G07 | ⬜ |
| G09 | 11 | Paket CRUD (`Packs` + `PackItems`, sıra + zaman kayması, "kullanıldığı paketler" uyarısı) | G08 | ⬜ |
| G10 | 12 | Zaman çizgisinde paket işaretleri: "şu saniyede bu paket", önizlemede çalışır | G09, G06 | ⬜ |
| G11 | 13 | Movie Maker tarzı dışa aktarma (tam çözünürlük, ilerleme, iptal, isteğe bağlı orijinal ses) | G04, G10 | ⬜ |
| G12 | 14 | Cilalama: hata mesajları, boş durumlar, ikon/başlık, sunum senaryosu, demo videosu | hepsi | ⬜ |

**Gerideysen kesilecekler (sırayla):** G11'de ses → G10 (paket işaretleri yerine "paketi şu saniyeden uygula" düğmesi) → G09 sadeleşir.
**Asla kesilmeyecek:** G02, G03, G08 (CRUD) ve login.

**Ek 3. yerleşik efekt** RGB kayma; zaman kalırsa vinyet ve zoom punch (sadece SQL seed + shader, kod gerekmez — K-005'in getirisi).

---

## Faz 2 · Kütüphane ve özel efekt (teslim sonrası)
- G-ShaderEditor: kullanıcının kendi SkSL efektini yazması + şema + derleme hatası gösterimi (F-003)
- GLSL/ShaderToy/ISF → SkSL yarı otomatik dönüştürücü (F-003, R-03, R-04)
- Hazır efekt kütüphanesi: 15–30 efekt, kategoriler, kaynak/lisans sütunları (F-005)
- Paket dışa/içe aktarma `.pkt.json` (F-008)
- Proje kaydetme: `Projects`, `TimelineEvents` tabloları
- Önizleme kare önbelleği (LRU)
- **Işık overlay'leri** (siyah zemin + add/screen, K-011) — katman sistemi gerekmez
- **VFX Factory köprüsü** (F-012): flaş/halka overlay'leri, SDF şekiller → SkSL, ortak paket JSON şeması

## Faz 3 · Katmanlar ve pişirilmiş varlıklar
- Katman sistemi (video + üst katmanlar), alfa birleştirme
- Chroma key efekti (yeşil ekran)
- Efekti objeye/yeşil ekrana uygulayıp alfalı klip olarak kaydetme (F-004, R-02)
- Geçiş efektleri (gl-transitions; iki kaynak)

## Faz 4 · Ses
- NAudio ile matematiksel SFX (vuruş, whoosh, glitch) (F-006)
- Paket = görüntü + ses; dışa aktarmada ses karıştırma (R-06)

## Faz 5+ · Deneysel
- Düğüm tabanlı efekt editörü (F-007)
- GPU önizleme (`SKGLControl`)
- Keyframe eğrileri

---

## Teslim kontrol listesi (her teslimden önce)
- [ ] `dotnet build` 0 hata, uygulama temiz makinede açılıyor (ffmpeg yolu, SQL script sırası README'de)
- [ ] Demo akışı baştan sona 2 kez denendi
- [ ] Test kullanıcıları ve örnek kısa video hazır
- [ ] `_PLANLAMA/` klasörü **silindi** (ve git geçmişinde istenmiyorsa temiz kopya alındı:
      `git archive --format=zip -o teslim.zip HEAD` klasör silinip commit edildikten sonra; geçmiş istenmiyorsa
      teslim zip'i yeterli, `.git` klasörü verilmez)
- [ ] `KULLANICILAR_VE_SIFRELER.txt` teslim paketinde var mı/yok mu — hocanın isteğine göre karar ver
