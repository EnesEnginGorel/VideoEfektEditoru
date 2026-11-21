using System;
using MyProject.Engine;
using MyProject.Engine.Keying;
using Newtonsoft.Json;

namespace VfxCli
{
    // G63: keycolor alt komutu. İş mantığı MyProject.Engine\Keying'de (MCP ile ortak JSON: KeyColorResult.ToJObject); burada yalnız argüman ayrıştırma var.
    internal static partial class Program
    {
        private static int CmdKeyColor(Args a)
        {
            string clipId = a.Require("clip", "--clip cl_1  (klip kimliği; vfxcli describe ile bakın)");
            long atMs = a.Has("at") ? ParseLong(a.Options["at"], "--at", "1500") : 0;   // verilmezse klibin ilk karesi
            ProjectDocument doc;
            if (!LoadProject(a.Positional[0], out doc)) return 1;

            ClipItem clip = doc.FindClip(clipId);
            if (!a.Has("at") && clip != null) atMs = clip.StartMs;
            KeyColorResult r = KeyColorService.EstimateForClip(doc, clipId, atMs);
            Console.Out.WriteLine(r.ToJObject(clipId).ToString(Formatting.Indented));
            return r.Ok ? 0 : 1;
        }
    }
}
