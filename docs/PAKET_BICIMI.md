# Paket dosyası biçimi (`.pkt.json`) — tek tanım

Bir **paket**, zamanlanmış preset grubudur (ör. "Darbe: shake + flaş + shake"). Paket dosyası onu tek dosya olarak
taşır: başka kullanıcı/bilgisayar içe aktarınca **aynı sonucu** alır. Bu belge biçimin tek tanımıdır; uygulama
(`MyProject.BLL\PackExchangeService.cs`) ve yapay zekâ aynı kurala uyar. Bir LLM yalnız bu belgeyle geçerli paket yazabilmelidir.

Temel kurallar:
- Dosya **kendi kendine yeter**: kullanılan presetlerin değerleri ve kullanıcı efektlerinin `.sksl` kodunun tamamı içine gömülür.
- **Veritabanı kimliği (Id) yoktur.** Efektlere `code` ile başvurulur: yerleşik efekt `"shake"`, kullanıcı efekti `"user/<code>"`.
  Yerleşik efektler gömülmez (her kurulumda zaten var).
- Zaman **tamsayı milisaniye**, alan adında birim (`offsetMs`, `durationMs`).
- Sayılar JSON sayısıdır (ondalık nokta: `0.5`, asla `0,5`). Metinler UTF-8.
- En çok **2 MB**, en çok **200 öğe**.

İki tür kombo dosyası vardır; uygulama ikisini de okur:

| Tür | `schemaVersion` | İçerik | Ne zaman |
|---|---|---|---|
| Preset listesi | `1` | `items` (aşağıdaki örnek) | Eski tür kombo; biçimi hiç değişmedi |
| Zaman çizgisinden kaydedilen | `2` | `content` ([aşağıda](#content--zaman-çizgisinden-kaydedilen-kombo-schemaversion-2)) | Efekt + yazı + ses efekti; keyframe, maske, karışım, modülatör dahil |

## Örnek dosya

Bu örnek testte gerçekten içe aktarılır (`tools\LibrarySandbox`), yani her zaman geçerlidir.

```json
{
  "schemaVersion": 1,
  "kind": "vfxpack",
  "exportedAtUtc": "2026-10-23T12:00:00Z",
  "app": "Video Efekt Editörü",
  "pack": { "name": "Örnek Darbe", "description": "Sarsıntı + sıcak flaş + kısa karartma, sonra hafif ikinci sarsıntı." },
  "items": [
    {
      "offsetMs": 0, "sortOrder": 0, "intensity": 1, "mix": 1, "seed": 48211,
      "preset": {
        "name": "Örnek Sert Shake", "effect": "shake", "durationMs": 340,
        "values": { "schemaVersion": 1, "params": { "amplitude": 40, "frequency": 14 },
                    "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" } }
      }
    },
    {
      "offsetMs": 0, "sortOrder": 1, "intensity": 0.8, "mix": 1, "seed": 1207,
      "preset": {
        "name": "Örnek Flaş", "effect": "flash", "durationMs": 283,
        "values": { "schemaVersion": 1, "params": { "strength": 0.85, "color": "#FFF2C0" },
                    "envelope": { "attackMs": 33, "holdMs": 0, "decayMs": 250, "curve": "exp" } }
      }
    },
    {
      "offsetMs": 120, "sortOrder": 2, "intensity": 1, "mix": 1, "seed": 9001,
      "preset": {
        "name": "Örnek Karartma", "effect": "user/karartma", "durationMs": 330,
        "values": { "schemaVersion": 1, "params": { "amount": 0.6 },
                    "envelope": { "attackMs": 30, "holdMs": 0, "decayMs": 300, "curve": "exp" } }
      }
    },
    {
      "offsetMs": 250, "sortOrder": 3, "intensity": 0.5, "mix": 0.8, "seed": 77,
      "preset": {
        "name": "Örnek Sert Shake", "effect": "shake", "durationMs": 340,
        "values": { "schemaVersion": 1, "params": { "amplitude": 40, "frequency": 14 },
                    "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" } }
      }
    }
  ],
  "effects": [
    {
      "code": "user/karartma",
      "name": "Karartma",
      "sksl": "/*{\n  \"schemaVersion\": 1,\n  \"code\": \"karartma\",\n  \"name\": \"Karartma\",\n  \"category\": \"Renk\",\n  \"description\": \"Görüntüyü kısa süre karartır.\",\n  \"blend\": \"normal\",\n  \"envelope\": { \"attackMs\": 30, \"holdMs\": 0, \"decayMs\": 300, \"curve\": \"exp\" }\n}*/\nuniform shader image;\nuniform float uEnv;\nuniform float uIntensity;\nuniform float amount;  // @label \"Miktar\" @min 0 @max 1 @default 0.6 @desc \"Tepe anında ne kadar kararacağı.\"\n\nhalf4 main(float2 p) {\n    half4 c = image.eval(p);\n    // Zarf tepedeyken renk (1 - amount) katına iner: kısa bir karartma\n    float k = 1.0 - amount * uEnv * uIntensity;\n    return half4(c.rgb * k, c.a);\n}\n"
    }
  ]
}
```

Aynı preset iki öğede geçiyor ("Örnek Sert Shake"): içe aktarmada **tek** preset oluşur, iki öğe ona başvurur.

## Alanlar

### Kök

| Alan | Zorunlu | Tür / değer | Açıklama |
|---|---|---|---|
| `schemaVersion` | evet | tamsayı, `1` (`items`) ya da `2` (`content`) | Biçim sürümü. Büyükse "desteklenmeyen sürüm" hatası. |
| `kind` | evet | `"vfxpack"` | Dosya türü. Başka değer → hata. |
| `exportedAtUtc` | hayır | metin, ISO 8601 UTC | Bilgi amaçlı; içe aktarmada okunmaz. |
| `app` | hayır | metin | Bilgi amaçlı (`"Video Efekt Editörü"`). |
| `pack` | evet | nesne | Paket adı ve açıklaması. |
| `items` | `content` yoksa | dizi, 1–200 öğe | Preset listesi kombosunun öğeleri. |
| `content` | `items` yoksa | nesne | Zaman çizgisinden kaydedilen kombonun içeriği. `items` ile birlikte verilmez. |
| `effects` | hayır | dizi | Gömülü kullanıcı efektleri. Yalnız yerleşik efekt kullanan pakette boş ya da hiç yok. |

### `pack`

| Alan | Zorunlu | Tür | Açıklama |
|---|---|---|---|
| `name` | evet | metin, 1–100 karakter | Paket adı. Kullanıcıda aynı adda paket varsa `"Ad (içe aktarıldı)"`, o da varsa `"Ad (içe aktarıldı) (2)"`… |
| `description` | hayır | metin, en çok 500 | Açıklama. |

### `items[i]`

| Alan | Zorunlu | Tür / aralık | Varsayılan | Açıklama |
|---|---|---|---|---|
| `offsetMs` | evet | tamsayı 0–600000 | — | Paketin başlangıcına göre gecikme (ms). |
| `sortOrder` | hayır | tamsayı ≥ 0 | dizideki sıra | Öğe sırası (çizim sırası). İçe aktarmada 0,1,2… olarak yeniden numaralanır. |
| `intensity` | hayır | sayı 0–4 | 1 | Şiddet çarpanı (`uIntensity`). |
| `mix` | hayır | sayı 0–1 | 1 | Orijinal görüntüyle karışım. |
| `seed` | hayır | tamsayı 0–16777215 | 0 | Rastgelelik tohumu. **Aynı sonuç için verin.** 0 ya da yoksa içe aktarmada rastgele atanır (uyarı). |
| `preset` | evet | nesne | — | Öğenin preseti (aşağıda). |

### `items[i].preset`

| Alan | Zorunlu | Tür | Açıklama |
|---|---|---|---|
| `name` | evet | metin, 1–100 | Preset adı. Kullanıcıda aynı adda preset varsa: efekti ve değerleri **birebir aynıysa** o kullanılır; değilse `"Ad (2)"`, `"Ad (3)"`… |
| `effect` | evet | metin | Yerleşik efekt kodu (`"shake"`) ya da `"user/<code>"`. `user/` başvurusu ya `effects` dizisinde gömülü ya da içe aktaran kullanıcının kütüphanesinde olmalı. |
| `durationMs` | hayır | tamsayı | Bilgi alanı: zarfın toplamı (attackMs + holdMs + decayMs). Uyuşmazsa uyarı; geçerli olan zarftır. |
| `values` | hayır | nesne | Preset değerleri; yoksa efektin varsayılanları. |

### `items[i].preset.values` (preset değerleri — efekt dosyasıyla aynı biçim)

```json
{ "schemaVersion": 1,
  "params":   { "amplitude": 40, "color": "#FFE0A0" },
  "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 300, "curve": "exp" } }
```

- `params`: anahtar = efektin parametre adı (efekt dosyasındaki `uniform` adı, ör. shake için `amplitude`, `frequency`).
  Sayı parametresi efektin `@min..@max` aralığında olmalı; renk `"#RRGGBB"`. Verilmeyen parametre varsayılanını alır.
  Parametre adları ve aralıkları: `docs\EFEKT_YAZMA.md` ve efektin `.sksl` dosyası.
- `envelope`: `attackMs`, `holdMs`, `decayMs` tamsayı 0–600000; `curve`: `exp`, `linear`, `smooth`, `bounce`. Verilmeyen alan efektin zarfını alır.
- **İçe aktarma sessizce düzeltmez:** aralık dışı değer, bilinmeyen parametre ya da geçersiz renk **hata**dır (dosya aynı sonucu vermezdi).

### `effects[i]` (gömülü kullanıcı efekti)

| Alan | Zorunlu | Tür | Açıklama |
|---|---|---|---|
| `code` | evet | `"user/<code>"` | `<code>` efektin üst bilgisindeki `code` ile **aynı** olmalı (küçük harfle başlar; a-z, 0-9, _; en çok 60). |
| `name` | hayır | metin | Bilgi amaçlı; geçerli ad efektin üst bilgisindeki `name`'dir. |
| `sksl` | evet | metin | Efekt dosyasının **tamamı** (üst bilgi dahil), JSON metni olarak (`\n`, `\"` kaçışlarıyla). Biçim: `docs\EFEKT_YAZMA.md`. İçe aktarmada ayrıştırılır **ve derlenir**. |

Kullanıcı efekti çakışmaları:
- Kullanıcıda aynı `code` + **aynı metin** (satır sonları `\r\n`/`\n` farkı yok sayılır) → mevcut efekt kullanılır, yenisi eklenmez.
- Aynı `code` + **farklı metin** → efekt `<code>_2` olarak eklenir (o da doluysa `_3`…; o adda birebir aynısı varsa o kullanılır).
  Efektin üst bilgisindeki `code` da yeni koda çevrilir ve bu paketteki presetlerin başvurusu `user/<code>_2` olur.

## `content` — zaman çizgisinden kaydedilen kombo (schemaVersion 2)

Seçilen öğelerin tamamı tek nesnedir. Aynı nesne veritabanında `Packs.ContentJson` sütununda durur ve motorun `placeCombo` komutuna aynen verilir
(vfxcli ve MCP de kullanır). Kod: `MyProject.Engine\Combo\ComboContent.cs`.

```json
{
  "schemaVersion": 2, "kind": "vfxpack",
  "pack": { "name": "Sert darbe", "description": "" },
  "content": {
    "schemaVersion": 1,
    "durationMs": 900,
    "lanes": [ { "kind": "effects" }, { "kind": "text" }, { "kind": "audio" } ],
    "items": [
      { "type": "effect", "lane": 0, "effect": "shake", "startMs": 0, "seed": 42, "intensity": 1, "mix": 1,
        "params": { "amplitude": { "keys": [ { "tMs": 0, "v": 60 }, { "tMs": 500, "v": 5 } ] }, "frequency": 14 },
        "envelope": { "attackMs": 40, "holdMs": 200, "decayMs": 500, "curve": "exp" } },
      { "type": "text", "lane": 1, "text": "DARBE", "startMs": 50, "durationMs": 850,
        "transform": { "x": 0.5, "y": 0.5, "scale": 1, "rotationDeg": 0, "opacity": 1 }, "style": { "sizePx": 200 } },
      { "type": "sfx", "lane": 2, "startMs": 0, "inMs": 0, "outMs": 600, "volume": 0.8,
        "synth": { "kind": "impact", "params": { "durationMs": 600 }, "seed": 7 } }
    ]
  },
  "effects": []
}
```

| Alan | Zorunlu | Açıklama |
|---|---|---|
| `schemaVersion` | evet | İçeriğin kendi sürümü: `1`. Daha büyükse reddedilir. |
| `durationMs` | hayır | Bilgi: kombonun süresi ("sona kadar" süren efekt sayılmaz). |
| `lanes` | evet | Katmanlar, **alttan üste**: `effects`, `text`, `audio`. Yazının efektin altında mı üstünde mi olduğunu bu sıra taşır; bırakırken korunur. `effects` katmanı şart değildir: yalnız yazıdan ya da ses efektinden kombo olur (G109). |
| `items` | evet | 1–200 öğe. Efektlerde dizideki sıra = zincir sırası. |
| `items[i].type` | evet | `effect`, `text` ya da `sfx`. Bilinmeyen tür **uyarıyla atlanır**: sonraki sürümlerin türleri (video yeri, geçiş) bu sürümde komboyu bozmaz. |
| `items[i].lane` | evet | `lanes` içindeki sıra; türü uymalı (effect→effects, text→text, sfx→audio). |
| `items[i].startMs` | evet | Kombonun başına göre, tamsayı ms, 0–600000. |

- Öğenin öteki alanları **proje dosyasıyla aynıdır** (`docs\PROJE_BICIMI.md`; piksel değerleri 1080p referanslı). Efektte `envelope` zorunludur. `id`, `sourcePackId` ve `media` yazılmaz.
- `sfx` = kodla üretilen ses efekti: dosya değil **tarif** (`synth`: tür + ayar + tohum). Başka bilgisayarda bayt bayt aynı ses üretilir.
- Vuruş/ses modülatöründe `media` yazılmaz: bırakılan projenin ilk sesi kullanılır.
- Alınmayanlar: video/fotoğraf/üretici klibi, geçiş, müzik, kullanıcının kendi ses dosyası.
- Kombonun kullandığı kullanıcı efektleri dışa aktarırken `effects` dizisine gömülür; içe aktarırken yeniden adlandırılırsa içerikteki başvuru da değişir.
- Hata yolları `content.` ile başlar: `content.items[0].params.amount.keys[1].v`.

**Bırakma** (`placeCombo {"atMs":2000,"label":"Sert darbe","content":{…}}`): zamanlar kaymaz; dolu ize denk gelen parça boş ya da yeni ize gider; öğeler tek grup olur;
tek geri al adımı. Artık bulunmayan efekt atlanır ve uyarıda adı yazar, kalanı bırakılır.

## İçe aktarma nasıl çalışır

1. **Önce hepsi doğrulanır**: kök alanlar, paket, her gömülü efekt (`EffectDescriptor.Parse` + `EffectCompiler.Compile`),
   her öğe ve preset değerleri (`PresetValues.TryParse` + kesin aralık kontrolü), efekt başvuruları.
2. Tek bir hata bile varsa **hiçbir şey yazılmaz**; tüm hatalar alan yollarıyla listelenir.
3. Hata yoksa efektler → presetler → paket → öğeler **tek veritabanı transaction'ında** yazılır. Yazım sırasında hata olursa
   transaction geri alınır: yarım içe aktarma olmaz.
4. Rapor: yeni paketin adı, eklenen/yeniden kullanılan efekt ve presetler, yeniden adlandırmalar (eski → yeni), uyarılar.

Dışa aktarma yalnız kullanıcının **kendi** paketinde çalışır. Dışa aktarılan dosyayı aynı kullanıcı içe aktarırsa efektler ve
(birebir aynı) presetler yeniden kullanılır, yalnız paket adı `"(içe aktarıldı)"` alır.

## Hatalar

Her hata `alan yolu: ne yanlış + geçerli değer/aralık (+ "Bunu mu demek istediniz")` biçimindedir
(`PackImportReport.Errors`: `Path` + `Message`). Örnekler:

| Alan yolu | Durum | Mesaj örneği |
|---|---|---|
| *(boş)* | dosya 2 MB'den büyük | `Dosya çok büyük: 2.40 MB; paket dosyası en çok 2 MB olabilir.` |
| *(boş)* | JSON bozuk | `JSON geçersiz (satır 3, sütun 7): ...` |
| `schemaVersion` | eksik / tamsayı değil / büyük | `3 desteklenmeyen sürüm; bu uygulama en çok 2 okur.` |
| `items` | `content` ile birlikte verilmiş | `"content" varken "items" verilmez; dosyada ikisinden yalnız biri olur.` |
| `kind` | yanlış tür | `"vfxpak" geçersiz; "vfxpack" olmalı. Bunu mu demek istediniz: 'vfxpack'?` |
| `pack.name` | eksik / boş / 100'den uzun | `eksik; boş olmayan metin olmalı.` |
| `items` | eksik / boş / 200'den fazla | `boş; paket en az 1 öğe içermelidir.` |
| `items[2].offsetMs` | aralık dışı / tamsayı değil | `700000 aralık dışında; geçerli aralık 0..600000.` |
| `items[0].intensity` | aralık dışı | `5 aralık dışında; geçerli aralık 0..4.` |
| `items[0].preset.effect` | bilinmeyen efekt | `"shak" diye bir yerleşik efekt yok. Bunu mu demek istediniz: 'shake'?` |
| `items[0].preset.effect` | gömülü olmayan kullanıcı efekti | `"user/dalga" bulunamadı: dosyanın "effects" dizisinde gömülü değil ve kütüphanenizde de yok.` |
| `items[0].preset.values.params.amplitude` | aralık dışı | `500 aralık dışında; geçerli aralık 0..80 px.` |
| `items[0].preset.values.params.amplitud` | bilinmeyen parametre | `'shake' efektinde böyle bir parametre yok. Bunu mu demek istediniz: 'amplitude'?` |
| `items[1].preset.values.params.color` | geçersiz renk | `"beyaz" geçerli bir renk değil; "#RRGGBB" biçiminde olmalı (ör. "#FFF2C0").` |
| `items[0].preset.values` | zarf hatası | `Preset: envelope.decayMs tamsayı milisaniye olmalı (ör. 300), bulunan: 0.5.` |
| `effects[0].code` | `user/` öneki yok / üst bilgiyle aynı değil / iki kez | `"user/a" ile efektin üst bilgisindeki code ("b") aynı olmalı ...` |
| `effects[0].sksl` | üst bilgi hatası / derleme hatası | `derlenemedi: Satır 14: unknown identifier 'yokBoyleBirSey'` |

Uyarılar (içe aktarmayı durdurmaz): bilinmeyen alan (yok sayılır, öneriyle), `seed` verilmemiş, `durationMs` zarfla uyuşmuyor,
gömülü efekt hiçbir öğede kullanılmıyor (yine de eklenir).

## Yapay zekâ için kısa tarif

1. Kullanacağın yerleşik efektlerin kodlarını ve parametre aralıklarını `docs\EFEKT_YAZMA.md` / `MyProject.Effects\BuiltIn\*.sksl`'den al.
2. Yeni efekt gerekiyorsa `docs\EFEKT_YAZMA.md`'ye göre tam `.sksl` yaz, JSON metnine kaçışlayıp `effects`'e koy; başvurusu `"user/<code>"`.
3. Her öğeye `offsetMs`, `seed` ve `preset` (`name`, `effect`, `values`) ver; değerleri aralıkta tut.
4. `schemaVersion: 1`, `kind: "vfxpack"` unutma. Kimlik (Id) alanı yazma.
