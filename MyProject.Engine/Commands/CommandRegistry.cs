using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Tüm komutların listesi. Her komut: ad + açıklama + argüman şeması + uygulama.
    /// Argüman doğrulaması şemadan genel olarak yapılır (ArgsValidator); komut gövdeleri yalnız anlamsal kuralları (efekt var mı, aralık, medya süresi) denetler.
    /// </summary>
    public static partial class CommandRegistry
    {
        private static readonly List<CommandDef> Defs;
        private static readonly List<CommandInfo> Infos;

        public static IReadOnlyList<CommandInfo> All { get { return Infos; } }

        /// <summary>Komut listesi JSON olarak (ad, açıklama, argüman şeması): LLM ve "vfxcli commands" için.</summary>
        public static string ToJson()
        {
            var arr = new JArray();
            foreach (CommandInfo i in Infos)
                arr.Add(new JObject { ["name"] = i.Name, ["description"] = i.Description, ["argsSchema"] = BeatUnits.Publish(i.Name, i.ArgsSchema) });   // G84: vuruş kabul eden alanlar
            return arr.ToString(Formatting.Indented);
        }

        internal static CommandDef Find(string name)
        {
            return Defs.FirstOrDefault(d => d.Info.Name == name);
        }

        internal static IEnumerable<string> Names { get { return Defs.Select(d => d.Info.Name); } }

        static CommandRegistry()
        {
            Defs = new List<CommandDef>();

            Add("setMedia",
                "Üzerinde çalışılan videoyu ve proje kare hızını ayarlar. Kare hızı kesir olarak verilir (\"30/1\", \"30000/1001\").",
                S.Obj(new JObject
                {
                    ["path"] = S.Str("Video dosyasının yolu (editörde çalışma kopyası)."),
                    ["sourcePath"] = S.Str("İsteğe bağlı: kullanıcının açtığı orijinal video. Çalışma kopyası silinirse editör videoyu buradan yeniden hazırlar."),
                    ["fps"] = S.Str("Kare hızı, kesir olarak: \"30/1\", \"30000/1001\" (29.97)."),
                    ["durationMs"] = S.Int("Video süresi, milisaniye.", 1),
                    ["width"] = S.Int("Görüntü genişliği, piksel (döndürme uygulanmış).", 2),
                    ["height"] = S.Int("Görüntü yüksekliği, piksel (döndürme uygulanmış).", 2),
                    ["sequenceFps"] = S.Str("Yalnız video bir PNG dizisinden üretildiyse: dizinin kare hızı, ör. \"30/1\". sourcePath dizinin ilk karesi olmalı.")
                }, new[] { "path", "fps", "durationMs", "width", "height" }, null),
                EffectCommands.SetMedia, null);

            Add("addEffect",
                "Efekt zincirine bir efekt ekler. Eksik parametreler ve zarf efektin varsayılanından doldurulur. Yeni öğenin kimliği (fx_N) sonuçta döner.",
                S.Obj(EffectCommands.ItemProps(true), new[] { "effect", "startMs" }, null),
                EffectCommands.AddEffect, null);

            Add("removeItem",
                "Efekt öğesini, klibi, yazıyı ya da grubu siler (grup silinince içindeki öğeler de silinir; yalnız grubu çözmek için ungroup). Kimliği bir daha kullanılmaz.",
                S.Obj(new JObject { ["id"] = S.Str("Öğenin kimliği, ör. \"fx_3\", \"cl_2\", \"tx_1\", \"gr_1\".") }, new[] { "id" }, null),
                EffectCommands.RemoveItem, null);

            Add("setParam",
                "Bir efekt öğesinin tek bir parametresini değiştirir (kaydırıcı sürükleme). Sayı parametresi min..max aralığında olmalı; renk \"#RRGGBB\" olmalı.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Efekt öğesinin kimliği, ör. \"fx_1\"."),
                    ["name"] = S.Str("Parametre adı, ör. \"amplitude\"."),
                    ["value"] = S.Any("Yeni değer: sayı ya da \"#RRGGBB\" renk metni.")
                }, new[] { "id", "name", "value" }, null),
                EffectCommands.SetParam,
                a => a["id"] != null && a["name"] != null ? "setParam|" + (string)a["id"] + "|" + (string)a["name"] : null);

            Add("setItem",
                "Efekt öğesinin ortak alanlarını değiştirir: başlangıç zamanı, şiddet, karışım, tohum, etiket, zarf. Verilmeyen alanlar değişmez; en az bir alan verilmeli.",
                S.Obj(EffectCommands.SetItemProps(), new[] { "id" }, null),
                EffectCommands.SetItem,
                a => a["id"] != null ? "setItem|" + (string)a["id"] : null);

            Add("applyStyle",
                "Efektin hazır hızlı stillerinden birini uygular: stilin parametreleri (ve varsa zarf alanları) öğeye yazılır, stilde olmayan ayarlar değişmez. " +
                "Stil adları listEffects çıktısında efektin 'styles' alanındadır. Adı yanlışsa geçerli stiller ve en yakın ad önerilir. Tek geri al adımı.",
                S.Obj(EffectCommands.ApplyStyleProps(), new[] { "id", "style" }, null),
                EffectCommands.ApplyStyle, null);

            Add("randomizeParams",
                "🎲 Zar: efektin @dice işaretli parametrelerini 'güzel aralık' içinde yeni değerlerle değiştirir ve efekt tohumunu (uSeed) yeniler. " +
                "Aynı tohum aynı değerleri verir (belirlenimli); tohum verilmezse belgeden türetilir. Keyframe'li parametrelere dokunmaz. Tek geri al adımı.",
                S.Obj(EffectCommands.RandomizeProps(), new[] { "id" }, null),
                EffectCommands.RandomizeParams, null);

            Add("moveItem",
                "Efekti zincirde başka sıraya taşır. Sıra efekt zincirinin uygulanma sırasıdır (önce bükme sonra renk ≠ tersi).",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Efekt öğesinin kimliği."),
                    ["toIndex"] = S.Int("Yeni sıra, 0 tabanlı (0 = zincirin başı).", 0)
                }, new[] { "id", "toIndex" }, null),
                EffectCommands.MoveItem, null);

            Add("placePack",
                "Bir efekt paketini zamana yerleştirir: her öğe atMs + offsetMs anına eklenir. Hepsi ya da hiçbiri eklenir; kimlikler sırayla döner. Yerleşen öğeler bir grup (gr_N, kombo) olarak da kaydedilir.",
                S.Obj(new JObject
                {
                    ["atMs"] = S.Int("Paketin yerleştirildiği an, milisaniye.", 0),
                    ["sourcePackId"] = S.Int("Paketin kitaplıktaki numarası (bilgi amaçlı, isteğe bağlı).", 0),
                    ["label"] = S.Str("İsteğe bağlı: oluşan grubun adı (ör. paketin adı)."),
                    ["layer"] = EffectCommands.LayerSchema(),
                    ["items"] = S.Arr(S.Obj(EffectCommands.PackItemProps(), new[] { "effect", "offsetMs" }, null), "Paketteki efektler.", 1)
                }, new[] { "atMs", "items" }, null),
                EffectCommands.PlacePack, null);

            Add("addMarker",
                "Zaman çizgisine bir işaret (ör. müzikte vuruş anı) ekler. Kimliği (mk_N) sonuçta döner.",
                S.Obj(new JObject
                {
                    ["atMs"] = S.Int("İşaretin anı, milisaniye.", 0),
                    ["label"] = S.Str("İsteğe bağlı kısa ad.")
                }, new[] { "atMs" }, null),
                EffectCommands.AddMarker, null);

            Add("setMarker",
                "İşaretin adını verir ya da değiştirir (G72). Boş metin (\"\") adı kaldırır. İşaretin anı değişmez. Ad zaten aynıysa belge değişmez (geri al adımı eklenmez).",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("İşaret kimliği, ör. \"mk_1\"."),
                    ["label"] = S.Str("Yeni kısa ad; \"\" = adı kaldır. Baştaki ve sondaki boşluklar atılır.")
                }, new[] { "id", "label" }, null),
                SetMarker, null);

            Add("removeMarker",
                "İşareti siler.",
                S.Obj(new JObject { ["id"] = S.Str("İşaret kimliği, ör. \"mk_1\".") }, new[] { "id" }, null),
                EffectCommands.RemoveMarker, null);

            AddTimelineCommands();
            AddTextCommands();   // G44
            AddLayerCommands();   // G57-B
            AddIntentCommands();   // G46 niyet komutları
            AddModulatorCommands();   // G60 modülatör
            AddClipTimeCommands();   // G68 klip zamanı (freezeFrame, hız rampası, ters oynatma)
            AddGeneratorCommands();   // G59 üretici (öteki komutlara üretici koruması takar; geçiş kancasından önce)
            AddSfxCommands();   // G76 kodla ses efekti (addSfx, placeSfxOnCuts)
            AddTempoCommands();   // G99 elle tempo (setTempo)
            AddMusicCommands();   // T5-1 kodla müzik (addMusic)
            AddComboCommands();   // G89 kombo (placeCombo)
            AddTransitionCommands();  // G53 geçişler (EN SON: öteki komutlara geçiş tutarlılığı kancasını takar)
            Infos = Defs.Select(d => d.Info).ToList();
        }

        // G72: işaret adı. Boş ad = null (JSON'da "label": null; adsız eklenen işaretle aynı biçim).
        private static void SetMarker(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            Marker m = c.Doc.FindMarker(id);
            if (m == null)
            {
                c.Err(ErrorCodes.NotFound, Msg.Concat(Msg.T("engine.effect.noMarkerWithId", "'{0}' kimlikli işaret bulunamadı.", id), c.Doc.Markers.Count == 0 ? Msg.T("engine.command.noMarkersYet", " Projede hiç işaret yok; önce addMarker ile ekleyin.") : null),
                    Suggest.Hint(id, c.Doc.Markers.Select(x => x.Id), Msg.T("engine.label.existingMarkers", "mevcut işaretler")), p + ".id");
                return;
            }
            string label = ((string)a["label"] ?? "").Trim();
            if (label.Length == 0) label = null;
            if (m.Label == label) { c.NoChange = true; return; }   // aynı ad: geçmişe boş adım eklenmez
            m.Label = label;
        }

        private static void Add(string name, string description, JObject schema, Action<CommandContext, JObject, string> apply, Func<JObject, string> key)
        {
            Defs.Add(new CommandDef
            {
                Info = new CommandInfo { Name = name, Description = description, ArgsSchema = schema },
                Apply = apply,
                CoalesceKey = key
            });
        }
    }
}
