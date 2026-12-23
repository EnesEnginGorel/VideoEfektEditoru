# Arayüz dili (G85)

Varsayılan dil Türkçedir; İngilizce ana ekranın **Ayarlar** sayfasından seçilir (ana ekran hemen değişir; açık editör yeniden açılınca). Seçim temayla aynı dosyada saklanır
(`%LOCALAPPDATA%\VideoEfektEditoru\settings.json`, `"language": "tr" | "en"`). Açık pencereler yeniden yazılmaz; yeni açılanlar yeni dildedir.

## Yeni metin nasıl eklenir
1. Anahtar seç: `ekran.ad`, İngilizce, camelCase (`export.start`). Birden çok ekranda aynı anlamdaysa `common.*`.
2. `MyProject.UI\Localization\tr.json` ve `en.json`'a **ikisine de** ekle; dosyalar anahtara göre (Ordinal) alfabetik sıralıdır.
3. Kodda `UiText.T("export.start")`; değer giriyorsa `UiText.F("presets.confirmDelete", name)` ve metinde `{0}`.
   - Anahtar çağrı yerinde düz yazılır (değişkenle anahtar kurma): test kaynak dosyalarını tarar.
   - Cümleyi parça birleştirerek kurma: tek anahtar + `{0}`, `{1}`. İki dilde sözcük sırası farklıdır.
4. `const` ya da `static readonly` alana `UiText.T` yazma (dil değişince eski kalır); `static string X { get { return UiText.T(…); } }` kullan.
5. `dotnet run --project tools\PackUiSandbox`: eksik/kullanılmayan anahtar, yer tutucu ve sığmayan yazı orada yakalanır.

Çevrilmeyenler: kullanıcının kendi adları (efekt, preset, kombo, iz içeriği), motorun/BLL'nin döndürdüğü iletiler, dosya biçimleri.
Sayı biçimleri (G86): EKRANA yazılan sayıda ondalık ayracı arayüz dilindedir (`UiText.Number(değer, "0.00")`: "4,0" / "4.0"); yüzde için
`common.percent` ("%37" / "37%"). Dosya adı, komut ve JSON biçimleri InvariantCulture kalır.

## Efekt, geçiş, üretici, parametre, stil ve kategori adları (G86-2)

Yerleşik efektlerin İngilizcesi `.sksl` dosyasında değil, `MyProject.UI\Localization\effects.en.json` içindedir; `EffectText` okur.
Anahtarlar: `kod`, `kod.desc`, `kod.param`, `kod.param.desc`, `kod.param.0` (seçenek sırası), `kod.style.Türkçe ad`, `@category.Ad`,
`@textstyle.Ad`, `@blend.kod`. Karşılığı olmayan anahtar Türkçe görünür; EditorUiSandbox eksikleri `UYARI` olarak listeler.
Yalnız gösterim çevrilir: belgeye, komutlara ve önbellek anahtarlarına asıl değer gider. Arama Türkçe ve İngilizce adı bulur.
Yeni yerleşik efekt eklerken aynı dosyaya İngilizce satırlarını da ekle (etiket birimi parantezde İngilizce: `Speed (patterns/s)`).

## Sözlük (aynı kavram = hep aynı sözcük)
| Türkçe | İngilizce |
|---|---|
| Efekt | Effect |
| Ayar / Preset | Preset |
| Kombo | Combo |
| Öğe (kombo içinde) | Item |
| Geçiş | Transition |
| Klip | Clip |
| Zaman çizgisi | Timeline |
| Anahtar kare | Keyframe |
| Zarf | Envelope |
| Yükseliş / Tutma / Sönüm | Attack / Hold / Decay |
| Eğri | Curve |
| Nabız | Pulse |
| Şiddet | Intensity |
| Karışım | Mix |
| Tohum | Seed |
| Gecikme | Delay |
| Önizleme | Preview |
| Tuval | Canvas |
| Dışa aktar / İçe aktar | Export / Import |
| Hazır ayar (dışa aktarma) | Preset |
| Kütüphanem | My Library |
| Projelerim | My Projects |
| Kaydet / Vazgeç / İptal | Save / Cancel / Cancel |
| Sil / Kaldır | Delete / Remove |
