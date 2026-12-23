using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    /// <summary>G82-E1: addEffect şemasının startMs metni, doğrulamanın gerçek sınırıyla uyuşmalı.</summary>
    internal static partial class Program
    {
        private static string StartMsText()
        {
            CommandInfo add = CommandRegistry.All.First(c => c.Name == "addEffect");
            return (string)add.ArgsSchema["properties"]["startMs"]["description"];
        }

        /// <summary>Eski yanlış cümle: sınırı ana medyanın süresine bağlıyor.</summary>
        private static bool SaysOldMediaLimit(string text) { return text.Contains("medya varsa"); }

        private static void T_G82()
        {
            Section("G82-E1) addEffect startMs: şema metni = gerçek sınır");
            string text = StartMsText();
            Check("metin eski 'medya varsa süreden küçük' sınırını söylemiyor", !SaysOldMediaLimit(text), text);
            Check("metin zaman çizgisi sınırını söylüyor", text.Contains("zaman çizgisinin süresinden"), text);
            Check("metin klip efektinde 'klibin başına göre' diyor", text.Contains("klibin başına göre") && text.Contains("klip süresinden"), text);
            Check("bilerek-boz: eski cümle denetimde yakalanır", SaysOldMediaLimit("Efektin başladığı an, milisaniye (medya varsa süreden küçük olmalı)."));

            // Ana medya 4000 ms, ama zaman çizgisi yazıyla 16000 ms'de bitiyor: sınır 16000
            EditorSession s = NewSession();
            Run(s, "setMedia", "{\"path\":\"klip.mp4\",\"fps\":\"30/1\",\"durationMs\":4000,\"width\":1920,\"height\":1080}");
            Run(s, "addText", "{\"text\":\"son\",\"startMs\":15000,\"durationMs\":1000}");
            CommandResult below = Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":15999}");
            Check("sınırın hemen altı (15999, medya süresinin çok ötesi) kabul", below.Ok, below.ToJson());
            ExpectError(s, "sınırın kendisi (16000) ret", "addEffect", "{\"effect\":\"shake\",\"startMs\":16000}", "OUT_OF_RANGE", "15999", "args.startMs");

            // Klip efekti: klip projede 5000'de başlar, startMs klibin başına göre
            EditorSession k = NewSession();
            string md = Run(k, "addMedia", "{\"path\":\"C:\\\\v\\\\a.mp4\",\"durationMs\":3000,\"width\":640,\"height\":360,\"hasAudio\":false}").CreatedIds[0];
            string cl = Run(k, "addClip", "{\"media\":\"" + md + "\",\"startMs\":5000}").CreatedIds[0];
            CommandResult inClip = Run(k, "addEffect", "{\"effect\":\"shake\",\"clip\":\"" + cl + "\",\"startMs\":2999}");
            Check("klip efekti: 2999 (klip süresi 3000) kabul", inClip.Ok, inClip.ToJson());
            ExpectError(k, "klip efekti: 3000 ret (proje anı 8000'de bitse de)", "addEffect", "{\"effect\":\"shake\",\"clip\":\"" + cl + "\",\"startMs\":3000}", "OUT_OF_RANGE", "2999", "args.startMs");
        }
    }
}
