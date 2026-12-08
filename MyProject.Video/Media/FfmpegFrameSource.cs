using System;

namespace MyProject.Video
{
    /// <summary>FrameReader'ı IFrameSource olarak sunan bağdaştırıcı (yalnız yönlendirir).</summary>
    internal sealed class FfmpegFrameSource : IFrameSource
    {
        private readonly FrameReader _r;

        public FfmpegFrameSource(FrameReader reader) { _r = reader; }

        public int Width { get { return _r.Width; } }
        public int Height { get { return _r.Height; } }
        public FrameRate Fps { get { return _r.Fps; } }
        public int FrameSizeBytes { get { return _r.FrameSizeBytes; } }
        public long FramesRead { get { return _r.FramesRead; } }
        public double StartSeconds { get { return _r.StartSeconds; } }
        public bool EndOfStream { get { return _r.EndOfStream; } }
        public string LastError { get { return _r.LastError; } }

        public bool ReadFrame(byte[] buffer) { return _r.ReadFrame(buffer); }
        public double TimeOfFrame(long frameIndex) { return _r.TimeOfFrame(frameIndex); }
        public FrameReadOutcome Finish(long expectedFrames = -1, int frameTolerance = FrameReadOutcome.DefaultFrameTolerance)
        {
            return _r.Finish(expectedFrames, frameTolerance);
        }
        public void Dispose() { _r.Dispose(); }
    }

    /// <summary>FrameWriter'ı IFrameSink olarak sunan bağdaştırıcı (yalnız yönlendirir).</summary>
    internal sealed class FfmpegFrameSink : IFrameSink
    {
        private readonly FrameWriter _w;

        public FfmpegFrameSink(FrameWriter writer) { _w = writer; }

        public int Width { get { return _w.Width; } }
        public int Height { get { return _w.Height; } }
        public FrameRate Fps { get { return _w.Fps; } }
        public int FrameSizeBytes { get { return _w.FrameSizeBytes; } }
        public long FramesWritten { get { return _w.FramesWritten; } }
        public string LastError { get { return _w.LastError; } }

        public void WriteFrame(byte[] bgra) { _w.WriteFrame(bgra); }
        public void Finish() { _w.Finish(); }
        public void Dispose() { _w.Dispose(); }
    }
}
