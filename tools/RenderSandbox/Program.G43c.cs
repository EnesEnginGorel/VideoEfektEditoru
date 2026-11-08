using System;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;

namespace RenderSandbox
{
    // G43-c: gizli iz önizlemede ve dışa aktarmada çizilmez (aynı kare gizli/açık karşılaştırması); kilit çizimi etkilemez.
    internal static partial class Program
    {
        private static void T_G43c_Hidden()
        {
            Section("G43-c) Gizli iz çizilmez");
            Media red = ColorMedia("g43c_red", "red"), blue = ColorMedia("g43c_blue", "blue");
            EditorSession s = PipSession(red, blue, out string pip);   // kırmızı zemin, üstünde mavi (tam kare)
            string topTrack = VideoTrackOf(s, pip);
            byte[] open = RenderAt(s.Snapshot(), 500);
            Check("açıkken üstteki mavi klip görünür", TopIsBlue(open));
            Cmd(s, "setTrack", "{\"id\":\"" + topTrack + "\",\"hidden\":true}");
            byte[] hidden = RenderAt(s.Snapshot(), 500);
            Pix("   gizliyken alttaki kırmızı görünür", hidden, 160, 90, 254, 0, 0);
            Check("bilerek-boz: gizli iz açıkken verilen kareyle AYNI değil (mavi ≠ kırmızı)", !TopIsBlue(hidden));
            Cmd(s, "setTrack", "{\"id\":\"" + topTrack + "\",\"hidden\":false}");
            byte[] again = RenderAt(s.Snapshot(), 500);
            Check("gizlemeyi kaldırınca kare birebir eski kare (bayt bayt)", again.SequenceEqual(open));
            Cmd(s, "setTrack", "{\"id\":\"" + topTrack + "\",\"locked\":true}");
            Check("kilitli iz yine çizilir (kare aynı)", RenderAt(s.Snapshot(), 500).SequenceEqual(open));
        }
    }
}
