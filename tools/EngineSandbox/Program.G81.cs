using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G81: efekt çoğaltılırken keyframe, maske, karışım ve modülatörler de kopyalanır (addEffect.copyFrom).
    internal static partial class Program
    {
        private static void T_G81()
        {
            Section("G81 efekt çoğaltma: addEffect.copyFrom keyframe + maske + karışım + modülatör taşır");
            EditorSession s = G45Videoless(10000);
            G45ImageClip(s, 0, 10000);
            string fx = Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":1000}").CreatedIds[0];
            Run(s, "setKeyframe", "{\"id\":\"" + fx + "\",\"path\":\"intensity\",\"tMs\":0,\"v\":0.2,\"ease\":\"smooth\"}");
            Run(s, "setKeyframe", "{\"id\":\"" + fx + "\",\"path\":\"intensity\",\"tMs\":300,\"v\":1.5}");
            Run(s, "setMask", "{\"id\":\"" + fx + "\",\"mask\":{\"shape\":\"ellipse\",\"x\":0.4,\"y\":0.5,\"w\":0.6,\"h\":0.5,\"feather\":0.1}}");
            Run(s, "setItem", "{\"id\":\"" + fx + "\",\"blend\":\"screen\"}");
            CommandResult mod = Run(s, "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"mix\",\"source\":\"lfo\",\"amount\":-0.3,\"lfo\":{\"shape\":\"sine\",\"hz\":2}}");
            EffectItem source = s.Document.FindItem(fx);
            Check("hazırlık: özgün efektte 2 keyframe, maske, screen, 1 modülatör",
                mod.Ok && source.Animations["intensity"].Count == 2 && source.Mask != null && source.Blend == "screen" && source.Modulators.Count == 1);

            CommandResult plain = Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":3000}");
            EffectItem bare = s.Document.FindItem(plain.CreatedIds[0]);
            Check("bilerek-boz (bugünkü yol): copyFrom olmadan hiçbiri taşınmaz", bare.Animations.Count == 0 && bare.Mask == null && bare.Modulators.Count == 0);

            CommandResult dup = Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":5000,\"copyFrom\":\"" + fx + "\"}");
            EffectItem copy = dup.Ok ? s.Document.FindItem(dup.CreatedIds[0]) : null;
            source = s.Document.FindItem(fx);
            Check("copyFrom: keyframe'ler (zaman, değer, eğri) kopyalandı",
                copy != null && copy.Animations["intensity"].Select(k => k.TMs + "/" + k.V + "/" + k.Ease).SequenceEqual(source.Animations["intensity"].Select(k => k.TMs + "/" + k.V + "/" + k.Ease)));
            Check("copyFrom: maske, karışım ve modülatör kopyalandı",
                copy != null && copy.Mask != null && copy.Mask.Shape == source.Mask.Shape && copy.Mask.X == source.Mask.X && copy.Blend == "screen"
                && copy.Modulators.Count == 1 && copy.Modulators[0].Target == "mix");
            Check("kopya DERİN: nesneler paylaşılmıyor",
                copy != null && !ReferenceEquals(copy.Mask, source.Mask) && !ReferenceEquals(copy.Animations["intensity"][0], source.Animations["intensity"][0])
                && !ReferenceEquals(copy.Modulators[0], source.Modulators[0]));
            int history = s.HistoryPosition;
            ExpectError(s, "bilerek-boz: olmayan copyFrom → NOT_FOUND", "addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"copyFrom\":\"fx_999\"}", ErrorCodes.NotFound, "fx_1", "copyFrom");
            ExpectError(s, "bilerek-boz: başka efektten copyFrom → INVALID_VALUE", "addEffect", "{\"effect\":\"flash\",\"startMs\":0,\"copyFrom\":\"" + fx + "\"}", ErrorCodes.InvalidValue, "shake", "copyFrom");
            Check("hatalı komut belgeye ve geri alma listesine dokunmaz", s.HistoryPosition == history);
        }
    }
}
