using System;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G72: işaret adı (setMarker). Arayüz testleri (ad kutusu, cetveldeki ad, vuruş/sessizlik/platform ayarları) EditorUiSandbox\G72Tests.cs'tedir.
    internal static partial class Program
    {
        private static void T_G72()
        {
            Section("G72) setMarker: ad ver, değiştir, boşla kaldır, geri al / yinele, hatalar, eski proje");
            EditorSession s = NewSession();
            Run(s, "addMarker", "{\"atMs\":1000}");
            Run(s, "addMarker", "{\"atMs\":2500,\"label\":\"eski ad\"}");
            string unnamed = s.Document.ToJson();
            long rev = s.Revision;

            CommandResult r = Run(s, "setMarker", "{\"id\":\"mk_1\",\"label\":\"Giriş\"}");
            string named = s.Document.ToJson();
            Check("G72 ad verildi: mk_1 = 'Giriş', an değişmedi, öteki işaret aynı", r.Ok && s.Document.FindMarker("mk_1").Label == "Giriş"
                && s.Document.FindMarker("mk_1").AtMs == 1000 && s.Document.FindMarker("mk_2").Label == "eski ad", r.Ok ? null : r.Errors[0].ToString());
            Check("G72 TEK geri al adımı; geçmiş satırı 'setMarker · mk_1 \"Giriş\"'", s.Revision == rev + 1 && s.History.Last().Label == "setMarker · mk_1 \"Giriş\"", s.History.Last().Label);
            Check("G72 geri al: BAYT BAYT adsız belge", s.Undo() && s.Document.ToJson() == unnamed);
            Check("G72 yinele: BAYT BAYT adlı belge", s.Redo() && s.Document.ToJson() == named);

            Run(s, "setMarker", "{\"id\":\"mk_1\",\"label\":\"  Köprü  \"}");
            Check("G72 ad değişti; baştaki/sondaki boşluklar atıldı", s.Document.FindMarker("mk_1").Label == "Köprü", s.Document.FindMarker("mk_1").Label);

            long same = s.Revision;
            int steps = s.History.Count;
            CommandResult again = Run(s, "setMarker", "{\"id\":\"mk_1\",\"label\":\"Köprü\"}");
            Check("G72 aynı ad: başarılı ama geri al adımı eklenmez, belge aynı", again.Ok && s.History.Count == steps && s.Revision == same, steps + " → " + s.History.Count + ", rev " + same + " → " + s.Revision);

            string before = s.Document.ToJson();
            CommandResult empty = Run(s, "setMarker", "{\"id\":\"mk_1\",\"label\":\"\"}");
            Check("G72 boş ad = adı kaldır (label null; yeni eklenen adsız işaretle aynı biçim)", empty.Ok && s.Document.FindMarker("mk_1").Label == null && s.Document.ToJson() == unnamed,
                s.Document.FindMarker("mk_1").Label);
            Check("G72 adı kaldırma geri alınır", s.Undo() && s.Document.ToJson() == before);
            Run(s, "setMarker", "{\"id\":\"mk_1\",\"label\":\"   \"}");
            Check("G72 yalnız boşluk da adı kaldırır", s.Document.FindMarker("mk_1").Label == null);

            ExpectError(s, "G72 olmayan işaret: NOT_FOUND + geçerli kimlikler", "setMarker", "{\"id\":\"isaret\",\"label\":\"x\"}", ErrorCodes.NotFound, "mk_1", "id");
            ExpectError(s, "G72 yakın kimlik: 'bunu mu demek istediniz'", "setMarker", "{\"id\":\"mk_11\",\"label\":\"x\"}", ErrorCodes.NotFound, "mk_1", "id");
            ExpectError(s, "G72 label zorunlu", "setMarker", "{\"id\":\"mk_1\"}", ErrorCodes.MissingArg, null, "label");
            CommandResult none = Run(NewSession(), "setMarker", "{\"id\":\"mk_1\",\"label\":\"x\"}");
            Check("G72 hiç işaret yokken ileti bunu söyler (addMarker öner)", !none.Ok && none.Errors[0].Message.Contains("hiç işaret yok") && none.Errors[0].Message.Contains("addMarker"),
                none.Ok ? "başarılı oldu" : none.Errors[0].Message);

            EditorSession batch = NewSession();
            CommandResult b = batch.Execute("[{\"command\":\"addMarker\",\"as\":\"m\",\"args\":{\"atMs\":800}},{\"command\":\"setMarker\",\"args\":{\"id\":\"$m\",\"label\":\"Nakarat\"}}]");
            Check("G72 Batch: eklenen işarete takma adla ad verilir, tek adım", b.Ok && batch.Document.Markers.Single().Label == "Nakarat" && batch.History.Count == 1);

            // Eski proje: adlı + adsız işaretli belge okunup yazılınca aynı kalır (yeni alan yok)
            ProjectLoadResult old = ProjectDocument.Parse(unnamed);
            Check("G72 eski proje bayt bayt aynı yazılır (yeni belge alanı yok)", old.Success && old.Document.ToJson() == unnamed, old.Success ? null : old.Errors[0].ToString());
            Check("bilerek-boz: ad verilmiş belge 'eski ile aynı' kontrolünden düşer", named != unnamed);

            JArray commands = JArray.Parse(CommandRegistry.ToJson());
            JToken info = commands.FirstOrDefault(c => (string)c["name"] == "setMarker");
            Check("G72 komut listesinde (vfxcli commands / MCP list_commands) şemasıyla: id + label zorunlu",
                info != null && info["argsSchema"]["required"].Select(t => (string)t).SequenceEqual(new[] { "id", "label" })
                && info["argsSchema"]["properties"]["label"] != null);
        }
    }
}
