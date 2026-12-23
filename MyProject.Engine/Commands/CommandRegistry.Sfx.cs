using MyProject.Engine.Audio.Sfx;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // G76 ses efekti komutları (kayıt). Uygulama: SfxCommands.cs. CommandRegistry'nin statik kurucusu AddSfxCommands()'ı çağırır.
    public static partial class CommandRegistry
    {
        private static void AddSfxCommands()
        {
            Add("addSfx",
                "KODLA ÜRETİLEN SES EFEKTİ ekler (telifsiz; whoosh, impact, riser, downlifter, bassdrop, glitch, shutter, swoosh_rev): sesi tohumdan formülle üretir, " +
                "ses izine atMs'ten başlayan klip olarak koyar. Aynı tür + ayar + tohum = aynı ses; seed değiştirince aynı türün başka çeşidi. " +
                "Medya havuzuna 'synth' tarifiyle girer (dosya silinirse/başka makinede yeniden üretilir). Tek geri al adımı; createdIds: medya (md_N) ve klip (cl_N). Katalog: listSfx.",
                S.Obj(SfxCommands.AddProps(), new[] { "kind", "atMs" }, null),
                SfxCommands.AddSfx, null);

            Add("placeSfxOnCuts",
                "NİYET KOMUTU: her kesmeye / geçişe / işarete / vuruşa bir ses efekti koyar: \"her kesmeye whoosh\" = {\"kind\":\"whoosh\",\"on\":\"cuts\"}. " +
                "Yerleşim türe göre: whoosh geçişin ortasına ortalanır, impact/bassdrop/shutter/glitch kesme anında başlar, riser/swoosh_rev kesmede BİTER (süresi kadar önce başlar), downlifter kesmede başlar. " +
                "Her sesin tohumu seed + i (aynı ses tekrar etmesin). every, offsetMs, fromMs/toMs ile seçilir; en çok 200 ses. on=beats: projenin tam sonundaki vuruşa ses konmaz (proje uzamasın). Atomik, TEK geri al adımı; createdIds: medya ve klipler.",
                S.Obj(SfxCommands.PlaceProps(), new[] { "kind", "on" }, null),
                SfxCommands.PlaceSfxOnCuts, null);
        }

        /// <summary>Ses efekti kataloğu (listSfx sorgusu): türler, açıklamaları, ayarları ve yerleşimleri. vfxcli sfx list ve MCP list_sfx buradan okur.</summary>
        public static JObject ListSfx()
        {
            return new JObject { ["kinds"] = JArray.Parse(SfxLibrary.ToJson()) };
        }

        public static string ListSfxJson()
        {
            return ListSfx().ToString(Newtonsoft.Json.Formatting.Indented);
        }
    }
}
