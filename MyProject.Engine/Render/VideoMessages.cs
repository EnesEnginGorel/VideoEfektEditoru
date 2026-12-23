using MyProject.Effects;
using MyProject.Video;

namespace MyProject.Engine
{
    /// <summary>Video katmanının sabit metinlerinin çeviri anahtarlı hâli (G87; Video katmanı anahtar bilmez).</summary>
    internal static class VideoMessages
    {
        public static MessageText ReadHint { get { return Msg.T("engine.render.videoReadHint", FrameReadOutcome.Hint); } }
    }
}
