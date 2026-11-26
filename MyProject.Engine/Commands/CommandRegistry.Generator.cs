using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // G59 üretici komutları (kayıt). Uygulama: GeneratorCommands.cs. CommandRegistry'nin statik kurucusu AddGeneratorCommands()'ı geçiş komutlarından
    // ÖNCE çağırır: o ana kadar kayıtlı bütün komutlara "üretici koruması" takılır (geçiş tutarlılığı kancası onun dışına sarılır).
    public static partial class CommandRegistry
    {
        private static void AddGeneratorCommands()
        {
            foreach (CommandDef d in Defs.ToList())
            {
                Action<CommandContext, JObject, string> original = d.Apply;
                string name = d.Info.Name;
                d.Apply = (c, a, p) => GeneratorCommands.Guard(name, original, c, a, p);
            }

            Add("addGenerator",
                "ÜRETİCİ KATMAN ekler: kaynağı video/foto değil formül olan klip (gradyan, akan gradyan, desen, gürültü, plazma, kutup ışığı, lens parlaması, düz renk). " +
                "Videosuz projede arka plan, videonun üstünde ışık/doku katmanı olur; sıradan klip gibi taşınır, kırpılır, bölünür, dönüşüm/maske/karışım/klip efekti alır. " +
                "Sonuç: klip kimliği (cl_N) ve üretici öğesinin kimliği (fx_N; setParam/setKeyframe/setModulator ona uygulanır). Batch'te \"as\" klip kimliğini adlandırır. " +
                "Parametreler: vfxcli catalog --generators. Tek geri al adımı.",
                S.Obj(GeneratorCommands.AddProps(), new[] { "generator" }, null),
                GeneratorCommands.AddGenerator, null);

            Add("setGenerator",
                "Üretici klibinin türünü değiştirir (ör. gradient → pattern). Aynı adlı ve uyumlu parametreler korunur; uymayanlar varsayılana döner ve uyarıda sayılır. " +
                "Öğe kimliği, tohum ve klip ayarları aynı kalır. Tek geri al adımı.",
                S.Obj(GeneratorCommands.SetProps(), new[] { "clip", "generator" }, null),
                GeneratorCommands.SetGenerator, null);
        }
    }
}
