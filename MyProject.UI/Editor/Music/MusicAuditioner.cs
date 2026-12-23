using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MyProject.Engine.Audio.Music;
using MyProject.Video;

namespace MyProject.UI.Editor.Music
{
    /// <summary>
    /// T5-2: müziğin üretimi ve dinlenmesi ARKA PLANDA. Projeye eklenecek WAV'ın AYNISI (<see cref="MusicFiles.Ensure"/>) üretilir.
    /// İşler sıraya girer (aynı dosyaya iki iş parçacığı birden yazmasın); durdurma hemen döner. Üretim yarıda kesilemez ama
    /// iptal edilen iş bitince ses ÇALMAZ: pencere kapanınca susar.
    /// </summary>
    internal sealed class MusicAuditioner : IDisposable
    {
        private const int WavHeaderBytes = 44;   // ham PCM bu başlıktan sonra
        private const int PollMs = 10;
        private const int ShutdownWaitMs = 500;  // süren üretim beklenmez; yalnız ses çıkışının bırakılması beklenir

        private readonly Func<IAudioOutput> _factory;
        private CancellationTokenSource _cts;
        private Task _task = Task.FromResult(0);

        public MusicAuditioner(Func<IAudioOutput> factory)
        {
            _factory = factory;
        }

        /// <summary>Son başlatılan işin kendisi (test bekler).</summary>
        public Task Completion { get { return _task; } }

        /// <summary>
        /// Parçayı üretir (ve <paramref name="play"/> ise çalar). ready = dosya hazır (çalma başlamadan), finished = iş bitti
        /// (null = sorunsuz). İkisi de ARKA PLAN iş parçacığında çağrılır.
        /// </summary>
        public void Start(string style, IDictionary<string, double> prms, int seed, bool play, Action ready, Action<string> finished)
        {
            Stop();
            var cts = new CancellationTokenSource();
            _cts = cts;
            var copy = new Dictionary<string, double>(prms, StringComparer.Ordinal);
            Task previous = _task;
            _task = Task.Run(() =>
            {
                previous.Wait();
                string error = null;
                try { error = Run(style, copy, seed, play, ready, cts.Token); }
                catch (Exception ex) { error = ex.Message; }
                finished(error);
            });
        }

        private string Run(string style, IDictionary<string, double> prms, int seed, bool play, Action ready, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return null;
            string error;
            string path = MusicFiles.Ensure(style, prms, seed, out error);
            if (path == null) return error;
            if (ct.IsCancellationRequested) return null;
            if (ready != null) ready();
            if (!play) return null;

            byte[] wav = File.ReadAllBytes(path);
            int count = (wav.Length - WavHeaderBytes) / AudioReader.BytesPerFrame * AudioReader.BytesPerFrame;
            var pcm = new byte[count];
            Buffer.BlockCopy(wav, WavHeaderBytes, pcm, 0, count);

            IAudioOutput output = _factory == null ? null : _factory();
            if (output == null) return UiText.T("sfx.noOutput");
            using (output)
            {
                if (!output.Open(out error)) return error;
                if (!output.Write(pcm, pcm.Length, () => ct.IsCancellationRequested)) return null;
                while (output.HasQueued && !ct.IsCancellationRequested) Thread.Sleep(PollMs);
                if (ct.IsCancellationRequested) output.Reset();
            }
            return null;
        }

        public void Stop()
        {
            CancellationTokenSource c = _cts;
            if (c != null) c.Cancel();
        }

        public void Dispose()
        {
            Stop();
            _task.Wait(ShutdownWaitMs);
        }
    }
}
