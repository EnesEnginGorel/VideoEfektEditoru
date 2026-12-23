using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    /// <summary>G80: koşulu sağlanmayan parametre uyarı verir (hata değil); kayıtlı projeler aynen açılır ve değerleri korunur.</summary>
    internal static partial class Program
    {
        private static bool Inactive(CommandResult r, string param)
        {
            return r.Warnings.Any(w => w.StartsWith("PARAM_INACTIVE", System.StringComparison.Ordinal) && w.Contains("'" + param + "'"));
        }

        private static void T_G80()
        {
            Section("G80) @showIf: komut uyarısı, katalog ve eski projeler");
            EditorSession s = NewSession();
            Run(s, "setMedia", "{\"path\":\"klip.mp4\",\"fps\":\"30/1\",\"durationMs\":8000,\"width\":1920,\"height\":1080}");

            CommandResult add = Run(s, "addEffect", "{\"effect\":\"lightleak\",\"startMs\":0,\"params\":{\"sx\":0.3,\"strength\":0.5}}");
            Check("addEffect: Kaynak=Otomatik iken sx verilince uyarı (komut yine uygulanır)", add.Ok && Inactive(add, "sx") && !Inactive(add, "strength"), add.ToJson());
            CommandResult point = Run(s, "addEffect", "{\"effect\":\"lightleak\",\"startMs\":1000,\"params\":{\"sx\":0.3,\"origin\":\"Nokta\"}}");
            Check("addEffect: aynı komutta origin=Nokta verilirse uyarı yok", point.Ok && !Inactive(point, "sx"), point.ToJson());

            string id = add.CreatedIds[0];
            CommandResult set = Run(s, "setParam", "{\"id\":\"" + id + "\",\"name\":\"sy\",\"value\":0.2}");
            Check("setParam: etkisizken PARAM_INACTIVE uyarısı, değer yazıldı", set.Ok && Inactive(set, "sy")
                && (double)s.Document.FindItem(id).Params["sy"] == 0.2, set.ToJson());
            Check("uyarı metni koşulu söylüyor", set.Warnings.Any(w => w.Contains("Kaynak = Nokta") && w.Contains("origin=1")), string.Join(" | ", set.Warnings));
            Run(s, "setParam", "{\"id\":\"" + id + "\",\"name\":\"origin\",\"value\":1}");
            CommandResult set2 = Run(s, "setParam", "{\"id\":\"" + id + "\",\"name\":\"sy\",\"value\":0.7}");
            Check("setParam: koşul sağlanınca uyarı yok", set2.Ok && set2.Warnings.Count == 0, set2.ToJson());

            // Kontrol eden parametre anahtarlı: anahtarlardan biri koşulu sağlıyorsa uyarı yok
            string uz = Run(s, "addEffect", "{\"effect\":\"sc_uzatma\",\"startMs\":2000,\"durationMs\":3000}").CreatedIds[0];
            Check("açı 0 iken cy uyarılır", Inactive(Run(s, "setParam", "{\"id\":\"" + uz + "\",\"name\":\"cy\",\"value\":0.4}"), "cy"));
            Run(s, "setKeyframe", "{\"id\":\"" + uz + "\",\"path\":\"params.angleDeg\",\"tMs\":0,\"v\":0}");
            Run(s, "setKeyframe", "{\"id\":\"" + uz + "\",\"path\":\"params.angleDeg\",\"tMs\":2000,\"v\":90}");
            Check("açı anahtarlı ve bir anahtarda 90: cy uyarısı yok", !Inactive(Run(s, "setParam", "{\"id\":\"" + uz + "\",\"name\":\"cy\",\"value\":0.6}"), "cy"));

            CommandResult gen = Run(s, "addGenerator", "{\"generator\":\"gradient\",\"startMs\":0,\"durationMs\":1000,\"params\":{\"color3\":\"#00FF00\"}}");
            Check("addGenerator: 2 renkte color3 verilince uyarı", gen.Ok && Inactive(gen, "color3"), gen.ToJson());

            // Katalog (vfxcli catalog / MCP bunu verir)
            var catalog = JArray.Parse(EffectCatalog.ToJson(new BuiltInEffectSource()));
            JToken leak = catalog.First(e => (string)e["code"] == "lightleak");
            Check("katalogda sx.showIf = origin=1", (string)leak["params"].First(p => (string)p["name"] == "sx")["showIf"] == "origin=1");
            Check("koşulsuz parametrede showIf alanı yok", leak["params"].First(p => (string)p["name"] == "strength")["showIf"] == null);

            // Eski proje: koşul ve not eklenen efektlerin uç/eski değerleri aynen açılır, değişmez ve yeniden yazılınca bayt bayt aynıdır
            EditorSession old = NewSession();
            Run(old, "setMedia", "{\"path\":\"klip.mp4\",\"fps\":\"30/1\",\"durationMs\":8000,\"width\":1920,\"height\":1080}");
            string a = Run(old, "addEffect", "{\"effect\":\"strobe\",\"startMs\":0,\"params\":{\"strength\":1}}").CreatedIds[0];
            string b = Run(old, "addEffect", "{\"effect\":\"sharpen\",\"startMs\":0,\"params\":{\"limit\":1}}").CreatedIds[0];
            string m = Run(old, "addEffect", "{\"effect\":\"mirror\",\"startMs\":0,\"params\":{\"axis\":0.7}}").CreatedIds[0];
            string f = Run(old, "addEffect", "{\"effect\":\"lightleak\",\"startMs\":0,\"params\":{\"sx\":0.1,\"sy\":0.9}}").CreatedIds[0];
            string json = old.Document.ToJson();
            ProjectLoadResult loaded = ProjectDocument.Parse(json);
            Check("eski proje hatasız açılır", loaded.Success, string.Join("; ", loaded.Errors.Select(e => e.ToString())));
            Check("uç ve etkisiz değerler aynen korunur", loaded.Success
                && (double)loaded.Document.FindItem(a).Params["strength"] == 1 && (double)loaded.Document.FindItem(b).Params["limit"] == 1
                && (double)loaded.Document.FindItem(m).Params["axis"] == 0.7 && (double)loaded.Document.FindItem(f).Params["sx"] == 0.1);
            Check("açıp yeniden yazınca bayt bayt aynı", loaded.Success && loaded.Document.ToJson() == json);

            // check-effect: sorunlu parametre uyarıdır, efekt geçerli kalır
            var trial = MyProject.Engine.Render.EffectTrial.Check("/*{ \"schemaVersion\": 1, \"code\": \"g80_ct\", \"name\": \"a\", \"category\": \"b\", \"description\": \"c\", \"blend\": \"normal\", \"envelope\": { \"attackMs\": 0, \"holdMs\": 500, \"decayMs\": 0 } }*/\n" +
                "uniform shader image;\nuniform float uEnv;\nuniform float good;   // @min 0 @max 1 @default 0.5\nuniform float unused; // @min 0 @max 1 @default 0.5\n" +
                "half4 main(float2 p) { half4 c = image.eval(p); return half4(mix(c.rgb, half3(1.0), good * uEnv), c.a); }\n");
            Check("check-effect: efekt geçerli, etkisiz parametre uyarılıyor", trial.Ok && trial.Warnings.Count == 1 && trial.Warnings[0].Contains("'unused'"),
                string.Join(" | ", trial.Warnings) + string.Join(" | ", trial.Problems.Select(x => x.ToString())));
        }
    }
}
