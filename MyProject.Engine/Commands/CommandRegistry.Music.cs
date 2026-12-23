using MyProject.Engine.Audio.Music;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // T5-1 kodla müzik komutu (kayıt). Uygulama: MusicCommands.cs. CommandRegistry'nin statik kurucusu AddMusicCommands()'ı çağırır.
    public static partial class CommandRegistry
    {
        private static void AddMusicCommands()
        {
            Add("addMusic",
                "KODLA ÜRETİLEN ARKA PLAN MÜZİĞİ ekler (telifsiz, örnek ses dosyası yok; tarz: phonk ya da trap): giriş → yükseliş → drop → ara → drop → çıkış, " +
                "hepsi ölçü başında; 48 kHz stereo, −14 LUFS. Aynı tarz + ayar + tohum = aynı parça. Vuruş, ölçü, bölüm ve drop anları KESİN bilinir ve analiz olarak " +
                "hazır gelir (analyze gerekmez): ardından placeOnBeats, alignToBeats, \"beat:8\" ve placeSfxOnCuts on=beats kullanılabilir. " +
                "Medya havuzuna 'synth' tarifiyle girer. Tek geri al adımı; createdIds: medya (md_N) ve klip (cl_N).",
                S.Obj(MusicCommands.AddProps(), new[] { "style" }, null),
                MusicCommands.AddMusic, null);
        }

        /// <summary>Müzik kataloğu (tarzlar, tempo aralıkları, ayarlar, bölümler): vfxcli music list ve MCP list_music buradan okur.</summary>
        public static JObject ListMusic()
        {
            return MusicCatalog.ToJObject();
        }

        public static string ListMusicJson()
        {
            return MusicCatalog.ToJson();
        }
    }
}
