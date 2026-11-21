using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // G53 geçiş komutları (kayıt). Uygulama: TransitionCommands.cs. CommandRegistry'nin statik kurucusu AddTransitionCommands()'ı EN SON çağırır:
    // böylece bütün öteki komutlara "geçişleri tutarlı tut" kancası takılabilir.
    public static partial class CommandRegistry
    {
        private static readonly string[] TransitionCommandNames = { "addTransition", "setTransition", "removeTransition", "setTransitionAll" };

        private static void AddTransitionCommands()
        {
            Add("addTransition",
                "İki KOMŞU klip arasına geçiş koyar (çıkan klip biterken giren klip belirir: fade, push, whip, glitch …). " +
                "Yer: fromClip + toClip (aynı video izinde bitişik: birinin bittiği an ötekinin başladığı an) ya da track + atMs (kesme anı). " +
                "Geçişler efekt değildir: katalogda ayrı 'transitions' listesindedir. Süre ve parametreler verilmezse geçişin varsayılanı olur. " +
                "Klipler taşınır/kırpılır/bölünür ve komşuluk bozulursa geçiş kendiliğinden kaldırılır (uyarı döner; geri al onu da geri getirir). Yeni kimlik (tr_N) sonuçta döner.",
                S.Obj(TransitionCommands.AddProps(), new[] { "transition" }, null),
                TransitionCommands.AddTransition, null);

            Add("setTransition",
                "Mevcut geçişin türünü, süresini, hizalamasını ya da parametrelerini değiştirir. Verilmeyen alanlar korunur; en az bir alan verilmeli.",
                S.Obj(TransitionCommands.SetProps(), new[] { "id" }, null),
                TransitionCommands.SetTransition,
                a => a["id"] != null ? "setTransition|" + (string)a["id"] : null);

            Add("removeTransition",
                "Geçişi kaldırır (iki klip yine sert kesmeyle birleşir). Kimlik bir daha kullanılmaz.",
                S.Obj(TransitionCommands.RemoveProps(), new[] { "id" }, null),
                TransitionCommands.RemoveTransition, null);

            Add("setTransitionAll",
                "Bir video izindeki HER kesmeye aynı geçişi koyar (olanın üzerine yazar): AMV / hızlı kurgu için tek komut. Yeni geçişlerin kimlikleri döner.",
                S.Obj(TransitionCommands.AllProps(), new[] { "track", "transition" }, null),
                TransitionCommands.SetTransitionAll, null);

            // Kanca: klip taşıyan/kırpan/bölen/silen HER komuttan sonra geçişlerin komşuluğu denetlenir; bozulanlar kaldırılır + uyarı.
            // Geçişsiz projede tek maliyet: TransitionRules.Any (iz sayısı kadar sayı kontrolü).
            foreach (CommandDef d in Defs.ToList())
            {
                if (Array.IndexOf(TransitionCommandNames, d.Info.Name) >= 0) continue;
                Action<CommandContext, JObject, string> original = d.Apply;
                if (d.Info.Name == "removeItem")
                {
                    // geçişin kimliği (tr_N) removeItem ile de silinebilsin (zaman çizgisinde Delete tuşu)
                    d.Apply = (c, a, p) =>
                    {
                        string id = a["id"] != null && a["id"].Type == JTokenType.String ? (string)a["id"] : null;
                        Track t;
                        TransitionItem tr = id == null ? null : TransitionRules.Find(c.Doc, id, out t);
                        if (tr != null) { TransitionRules.Find(c.Doc, id, out t); t.Transitions.Remove(tr); return; }
                        original(c, a, p);
                        KeepTransitionsConsistent(c);
                    };
                    continue;
                }
                d.Apply = (c, a, p) => { original(c, a, p); KeepTransitionsConsistent(c); };
            }
        }

        private static void KeepTransitionsConsistent(CommandContext c)
        {
            if (c.Errors.Count > 0 || !TransitionRules.Any(c.Doc)) return;
            TransitionRules.Reconcile(c.Doc, c.Warnings);
        }
    }
}
