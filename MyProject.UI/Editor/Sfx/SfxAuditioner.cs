using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MyProject.Engine.Audio.Sfx;
using MyProject.Video;

namespace MyProject.UI.Editor.Sfx
{
    /// <summary>
    /// T2b: ses efektini projeye eklemeden dinletir. Motorun projede kullanacağı WAV'ın AYNISINI üretir (<see cref="SfxFiles.Ensure"/>) ve
    /// önizlemenin ses çıkışından (waveOut) çalar. Üretim ve yazma arka planda; <see cref="Stop"/> hemen döner, <see cref="Dispose"/> süren
    /// işi bekler (pencere kapanınca ses de iş parçacığı da biter).
    /// </summary>
    internal sealed class SfxAuditioner : IDisposable
    {
        /// <summary>SfxFiles.WriteWav'ın yazdığı başlığın boyu: ham PCM bundan sonra başlar.</summary>
        private const int WavHeaderBytes = 44;
        private const int PollMs = 10;
        private const int ShutdownWaitMs = 3000;

        private readonly Func<IAudioOutput> _factory;
        private CancellationTokenSource _cts;
        private Task _task;

        public SfxAuditioner(Func<IAudioOutput> factory)
        {
            _factory = factory;
        }

        /// <summary>Son başlatılan çalmanın işi (hiç çalınmadıysa bitmiş iş).</summary>
        public Task Completion { get { return _task ?? Task.FromResult(0); } }

        /// <summary>
        /// Süren sesi keser ve yenisini başlatır. finished ARKA PLAN iş parçacığında çağrılır: null = sonuna kadar çalındı ya da
        /// durduruldu, metin = çalınamama nedeni.
        /// </summary>
        public void Play(string kind, IDictionary<string, double> prms, int seed, Action<string> finished)
        {
            Stop();
            var cts = new CancellationTokenSource();
            _cts = cts;
            var copy = new Dictionary<string, double>(prms, StringComparer.Ordinal);
            Task previous = _task;
            _task = Task.Run(() =>
            {
                if (previous != null) previous.Wait();   // iki ses üst üste binmesin
                string error = null;
                try { error = Run(kind, copy, seed, cts.Token); }
                catch (Exception ex) { error = ex.Message; }
                finished(error);
            });
        }

        private string Run(string kind, IDictionary<string, double> prms, int seed, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return null;
            string error;
            string path = SfxFiles.Ensure(kind, prms, seed, out error);
            if (path == null) return error;
            byte[] wav = File.ReadAllBytes(path);
            int count = (wav.Length - WavHeaderBytes) / AudioReader.BytesPerFrame * AudioReader.BytesPerFrame;
            var pcm = new byte[count];
            Buffer.BlockCopy(wav, WavHeaderBytes, pcm, 0, count);
            if (ct.IsCancellationRequested) return null;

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
            if (_task != null) _task.Wait(ShutdownWaitMs);
        }
    }
}
