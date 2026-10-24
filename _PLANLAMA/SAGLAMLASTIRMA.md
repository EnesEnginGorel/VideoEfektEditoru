# Sağlamlaştırma günü — kontrol listesi (2026-10-23)

> Öğrenci uygular, BM yönlendirir. Sonuç: ✅ / ❌ (bulgu no) / ⏭ atlandı. Bulgular en altta, öncelikli; G26+ görevlerine dönüşür.
> Başlangıç: commit `200926e`, BM strict check.ps1 → çıkış 0, 12 sandbox GEÇTİ, ~157 sn.

## a. README'yi baştan uygula
| # | Adım | Sonuç |
|---|---|---|
| a1 | `sqlcmd ... CreateDatabase.sql` ve `CreateEffectTables.sql` (mevcut DB'ye 2. kez → idempotent mi, hata yok mu) | |
| a2 | `ffmpeg -version` + `ffmpeg -filters \| findstr zscale` (BM: 8.1.2 full, zscale var) | ✅ BM |
| a3 | `dotnet build MyProject.sln` 0 hata (exe kapalıyken) | |
| a4 | exe'yi README yolundan aç; ilk açılış süresi (sn) | |
| a5 | Giriş ekranı → "Hesap oluştur" → yeni hesap → giriş → User menüsü | |
| a6 | Yönetici yükseltme SQL'i (README 7. adım) → çıkış/giriş → Admin menüsü | |

## b. Gerçek telefon klipleri (`C:\Proje\testdata\`, git'e girmez)
| # | Klip | İçe aktarma süresi | Yön doğru mu | Renk doğal mı | Önizleme akıcı mı | Sonuç |
|---|---|---|---|---|---|---|
| b1 | yatay, 5–15 sn | | | | | |
| b2 | dikey, 5–15 sn | | | | | |
| b3 | HDR (varsa) | | | | | |
| b4 | 2. açılış önbellekten anında mı | | | | | |

## c. Elle tur (2–3 kez, farklı kliplerle)
| # | Adım | Tur 1 | Tur 2 |
|---|---|---|---|
| c1 | Kütüphaneden gerçek fareyle sürükle-bırak (efekt, preset, paket) | | |
| c2 | Kafayı hızla ileri-geri sürükle; bırakınca doğru karede mi; Home/End | | |
| c3 | Parametre kaydırıcısını uzun sürükle → **tek** Geri Al hepsini geri alıyor mu | | |
| c4 | Preset kaydet → Presetlerim kartı → üstüne gelince oynuyor mu | | |
| c5 | Paket kur (3 öğe) → zaman çizgisine bırak → tek Geri Al | | |
| c6 | Shader editörü: yeni efekt, bilerek hata (satır no doğru mu), düzelt, kaydet → kütüphanede | | |
| c7 | Tema düğmesi: koyu/açık; başlık çubuğu koyu mu; okunmayan/beyaz parça var mı | | |
| c8 | Dışa aktar 1080p; sırada başka pencereye geç → kare/sn düşüyor mu (önce/sonra) | | |
| c9 | Dışa aktarmayı iptal → yarım dosya silindi mi | | |
| c10 | Çıktı mp4'ü oynatıcıda aç: ses var mı, efektler önizlemeyle aynı mı | | |

## d. Sunum yedeği
| # | Adım | Sonuç |
|---|---|---|
| d1 | `tools\demo\demo_hazirla.ps1 -Video testdata\yatay.mp4` | |
| d2 | aynısı dikey klip | |
| d3 | docs\SUNUM.md akışı bir kez, süre tut (hedef ≤ 10 dk) | |

## Bulgular
| No | Öncelik | Bulgu (tek satır) | Görev |
|---|---|---|---|
