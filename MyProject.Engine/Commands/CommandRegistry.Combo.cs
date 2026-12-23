using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // G89 kombo komutu (kayıt). Uygulama: Combo\ComboCommands.cs; içerik biçimi: Combo\ComboContent.cs ve docs\PAKET_BICIMI.md.
    public static partial class CommandRegistry
    {
        private static void AddComboCommands()
        {
            Add("placeCombo",
                "KOMBO bırakır: birlikte kaydedilmiş efekt + yazı + ses efektlerini (keyframe, maske, modülatör, tohum dahil) atMs'ten başlayarak ekler. " +
                "Zamanlar kaymaz; dolu ize denk gelen parça boş ya da yeni ize gider, var olan hiçbir şey değişmez. Artık bulunmayan efekt uyarıyla atlanır, kalanı bırakılır. " +
                "Öğeler tek grup (gr_N) olur; tek geri al adımı; createdIds: kombonun öğeleri. (Yalnız preset listesinden oluşan eski kombolar için placePack.)",
                S.Obj(new JObject
                {
                    ["atMs"] = S.Int("Kombonun başladığı an, milisaniye.", 0),
                    ["content"] = S.FreeObj("Kombo içeriği: {\"schemaVersion\":1,\"lanes\":[{\"kind\":\"effects\"}],\"items\":[{\"type\":\"effect|text|sfx\",\"lane\":0,\"startMs\":0,…}]}. " +
                                            "Öğe alanları proje dosyasındakiyle aynıdır (id yok); sfx öğesinde media yerine synth {kind, params, seed}. Ayrıntı: docs\\PAKET_BICIMI.md."),
                    ["label"] = S.Str("İsteğe bağlı: oluşan grubun adı (kombonun adı)."),
                    ["sourcePackId"] = S.Int("Kombonun kitaplıktaki numarası (bilgi amaçlı, isteğe bağlı).", 0),
                    ["layer"] = EffectCommands.LayerSchema()
                }, new[] { "atMs", "content" }, null),
                ComboCommands.PlaceCombo, null);
        }
    }
}
