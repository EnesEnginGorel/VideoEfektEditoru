using System;
using System.Threading;

namespace MyProject.Video
{
    /// <summary>
    /// ffmpeg uygulaması: bugünkü FrameReader / FrameWriter / VideoInfo / MediaImporter sınıflarını ince bağdaştırıcılarla sarar.
    /// Hiçbir davranış eklemez; istisnalar ve sonuçlar sarılan sınıfınkiyle aynıdır.
    /// </summary>
    public sealed class FfmpegMediaBackend : IMediaBackend
    {
        private static readonly IMediaProbe ProbeImpl = new FfmpegProbe();
        private static readonly IMediaImporter ImporterImpl = new FfmpegImporter();

        public string Name { get { return "ffmpeg"; } }
        public IMediaProbe Probe { get { return ProbeImpl; } }
        public IMediaImporter Importer { get { return ImporterImpl; } }

        public IFrameSource OpenReader(string path, int width, int height, FrameRate fps, double startSeconds, string sourceColorSpace)
        {
            return new FfmpegFrameSource(new FrameReader(path, width, height, fps, startSeconds, sourceColorSpace));
        }

        public IFrameSink OpenWriter(string outputPath, int width, int height, FrameRate fps, string audioSourcePath, EncodeOptions encode)
        {
            return new FfmpegFrameSink(new FrameWriter(outputPath, width, height, fps, audioSourcePath, encode));
        }

        private sealed class FfmpegProbe : IMediaProbe
        {
            public VideoInfo Probe(string path) { return VideoInfo.Probe(path); }
        }

        private sealed class FfmpegImporter : IMediaImporter, IImageSequenceImporter
        {
            public ImportResult Import(string sourcePath, IProgress<double> progress, CancellationToken ct)
            {
                return MediaImporter.Import(sourcePath, progress, ct);
            }

            public ImportResult ImportSequence(string framePath, FrameRate fps, IProgress<double> progress, CancellationToken ct)
            {
                return MediaImporter.ImportSequence(framePath, fps, progress, ct);
            }

            public string SourceHint { get { return MediaImporter.SourceHint; } }
        }
    }

    /// <summary>Değişmez, paylaşılan varsayılan altyapı (ffmpeg). Değiştirilebilir küresel durum YOKTUR: başka altyapı kurucu/seçenekle verilir.</summary>
    public static class MediaBackends
    {
        public static readonly IMediaBackend Default = new FfmpegMediaBackend();
    }
}
