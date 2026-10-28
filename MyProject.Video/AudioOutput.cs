using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MyProject.Video
{
    /// <summary>
    /// Ses çıkışı: 48 kHz, 16 bit, stereo PCM (AudioReader'ın verdiği biçim). Yazma tek iş parçacığından (besleyici) yapılır;
    /// Pause/Resume/Reset ve PlayedFrames başka iş parçacığından da çağrılabilir. Testte gerçek zamanlı tüketen sahte çıkışla değiştirilir.
    /// </summary>
    public interface IAudioOutput : IDisposable
    {
        /// <summary>Aygıtı açar. Aygıt yoksa/açılamazsa false ve insanın okuyacağı neden (hata değil: önizleme sessiz sürer).</summary>
        bool Open(out string error);

        /// <summary>
        /// count baytı (BytesPerFrame katı) çalma kuyruğuna ekler; kuyruk doluysa yer açılana kadar BEKLER.
        /// cancel işaretlenirse beklemeyi bırakıp false döner.
        /// </summary>
        bool Write(byte[] data, int count, Func<bool> cancel);

        /// <summary>Çalmayı duraklatır / sürdürür (kuyruk korunur).</summary>
        void Pause();
        void Resume();

        /// <summary>Kuyruğu boşaltır ve sayacı sıfırlar (Seek/Stop sonrası yeni konumdan başlamak için).</summary>
        void Reset();

        /// <summary>Son Reset'ten bu yana HOPARLÖRDEN ÇIKMIŞ örnek çerçevesi sayısı (kanal başına örnek). Ses saati budur.</summary>
        long PlayedFrames { get; }

        /// <summary>Kuyruğa yazılmış ama henüz çalınmamış veri var mı.</summary>
        bool HasQueued { get; }

        /// <summary>Ses seviyesi 0–1 (örnekler bu katsayıyla çarpılır; sonraki yazımlarda etkili).</summary>
        float Volume { get; set; }
    }

    /// <summary>
    /// Windows waveOut (winmm.dll, P/Invoke; NuGet yok) üzerinden ses çıkışı. 5 tampon × 50 ms: biri çalarken diğerleri
    /// sırada bekler, toplam ~250 ms gecikme. Tamponlar yönetilmeyen bellekte (Marshal.AllocHGlobal) durur: Windows çalarken
    /// adresleri değişmemeli (yönetilen dizi çöp toplayıcıyla taşınabilirdi).
    /// </summary>
    public sealed class WaveOutAudioOutput : IAudioOutput
    {
        public const int BufferCount = 5;
        public const int BufferMs = 50;
        private const int BufferBytes = AudioReader.SampleRate * BufferMs / 1000 * AudioReader.BytesPerFrame;   // 9600 bayt

        private readonly object _lock = new object();
        private readonly AutoResetEvent _done = new AutoResetEvent(false);
        private IntPtr _device;
        private readonly IntPtr[] _headers = new IntPtr[BufferCount];
        private readonly IntPtr[] _data = new IntPtr[BufferCount];
        private readonly short[] _scratch = new short[BufferBytes / 2];
        private int _next;
        private volatile float _volume = 1f;
        private bool _disposed;

        public float Volume
        {
            get { return _volume; }
            set { _volume = value < 0f ? 0f : value > 1f ? 1f : value; }
        }

        public bool Open(out string error)
        {
            error = null;
            if (_device != IntPtr.Zero) return true;
            if (waveOutGetNumDevs() == 0) { error = "Ses aygıtı bulunamadı: önizleme sessiz oynatılıyor."; return false; }

            var format = new WAVEFORMATEX
            {
                wFormatTag = 1,   // WAVE_FORMAT_PCM
                nChannels = AudioReader.Channels,
                nSamplesPerSec = AudioReader.SampleRate,
                wBitsPerSample = 16,
                nBlockAlign = AudioReader.BytesPerFrame,
                nAvgBytesPerSec = AudioReader.SampleRate * AudioReader.BytesPerFrame,
                cbSize = 0
            };
            IntPtr device;
            int r = waveOutOpen(out device, WAVE_MAPPER, ref format, _done.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT);
            if (r != 0) { error = "Ses aygıtı açılamadı (waveOut hata " + r + "): önizleme sessiz oynatılıyor."; return false; }
            _device = device;

            int headerSize = Marshal.SizeOf(typeof(WAVEHDR));
            for (int i = 0; i < BufferCount; i++)
            {
                _data[i] = Marshal.AllocHGlobal(BufferBytes);
                _headers[i] = Marshal.AllocHGlobal(headerSize);
                var h = new WAVEHDR { lpData = _data[i], dwBufferLength = BufferBytes, dwFlags = 0 };   // hazırlamadan önce bayraklar 0 olmalı
                Marshal.StructureToPtr(h, _headers[i], false);
                waveOutPrepareHeader(_device, _headers[i], headerSize);
                // Hazırlama WHDR_PREPARED ekler; "boş" olduğunu belirtmek için DONE'u yeniden koy
                SetFlags(i, GetFlags(i) | WHDR_DONE);
            }
            return true;
        }

        public bool Write(byte[] data, int count, Func<bool> cancel)
        {
            if (_device == IntPtr.Zero) return false;
            int offset = 0;
            while (offset < count)
            {
                // Sıradaki tampon çalınıp bitene (DONE) kadar bekle; olay her biten tamponda tetiklenir
                while ((GetFlags(_next) & WHDR_DONE) == 0)
                {
                    if (cancel != null && cancel()) return false;
                    _done.WaitOne(10);
                }
                if (cancel != null && cancel()) return false;

                int n = Math.Min(BufferBytes, count - offset);
                n -= n % AudioReader.BytesPerFrame;
                if (n <= 0) break;
                // Ses seviyesi: her 16 bitlik örnek katsayıyla çarpılır (1 = olduğu gibi, 0 = sessiz)
                float vol = _volume;
                int samples = n / 2;
                for (int i = 0; i < samples; i++)
                {
                    int s = (short)(data[offset + 2 * i] | (data[offset + 2 * i + 1] << 8));
                    _scratch[i] = (short)(s * vol);
                }
                lock (_lock)
                {
                    if (_device == IntPtr.Zero) return false;
                    Marshal.Copy(_scratch, 0, _data[_next], samples);
                    SetLength(_next, n);
                    SetFlags(_next, GetFlags(_next) & ~WHDR_DONE);
                    int r = waveOutWrite(_device, _headers[_next], Marshal.SizeOf(typeof(WAVEHDR)));
                    if (r != 0) { SetFlags(_next, GetFlags(_next) | WHDR_DONE); return false; }
                }
                _next = (_next + 1) % BufferCount;
                offset += n;
            }
            return true;
        }

        public void Pause() { lock (_lock) if (_device != IntPtr.Zero) waveOutPause(_device); }

        public void Resume() { lock (_lock) if (_device != IntPtr.Zero) waveOutRestart(_device); }

        public void Reset()
        {
            lock (_lock)
            {
                if (_device == IntPtr.Zero) return;
                waveOutReset(_device);     // bekleyen tamponları DONE yapar, konumu 0'lar
                waveOutRestart(_device);   // duraklatılmışsa sonraki yazım hemen çalsın
                _next = 0;
            }
        }

        public long PlayedFrames
        {
            get
            {
                lock (_lock)
                {
                    if (_device == IntPtr.Zero) return 0;
                    var t = new MMTIME { wType = TIME_SAMPLES };
                    if (waveOutGetPosition(_device, ref t, Marshal.SizeOf(typeof(MMTIME))) != 0 || t.wType != TIME_SAMPLES) return 0;
                    return t.u;
                }
            }
        }

        public bool HasQueued
        {
            get
            {
                if (_device == IntPtr.Zero) return false;
                for (int i = 0; i < BufferCount; i++) if ((GetFlags(i) & WHDR_DONE) == 0) return true;
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (_lock)
            {
                if (_device != IntPtr.Zero)
                {
                    waveOutReset(_device);
                    int headerSize = Marshal.SizeOf(typeof(WAVEHDR));
                    for (int i = 0; i < BufferCount; i++) waveOutUnprepareHeader(_device, _headers[i], headerSize);
                    waveOutClose(_device);
                    _device = IntPtr.Zero;
                }
                for (int i = 0; i < BufferCount; i++)
                {
                    if (_data[i] != IntPtr.Zero) { Marshal.FreeHGlobal(_data[i]); _data[i] = IntPtr.Zero; }
                    if (_headers[i] != IntPtr.Zero) { Marshal.FreeHGlobal(_headers[i]); _headers[i] = IntPtr.Zero; }
                }
            }
            _done.Dispose();
        }

        // ---------------------------------------------------------------- WAVEHDR alanları (yönetilmeyen bellekte)

        private static readonly int FlagsOffset = Marshal.OffsetOf(typeof(WAVEHDR), "dwFlags").ToInt32();
        private static readonly int LengthOffset = Marshal.OffsetOf(typeof(WAVEHDR), "dwBufferLength").ToInt32();

        // dwFlags'ı Windows ses iş parçacığı değiştirir: her okumada bellekten taze oku
        private int GetFlags(int i) { return Marshal.ReadInt32(_headers[i], FlagsOffset); }
        private void SetFlags(int i, int flags) { Marshal.WriteInt32(_headers[i], FlagsOffset, flags); }
        private void SetLength(int i, int length) { Marshal.WriteInt32(_headers[i], LengthOffset, length); }

        // ---------------------------------------------------------------- winmm

        private const int WAVE_MAPPER = -1;
        private const int CALLBACK_EVENT = 0x00050000;
        private const int WHDR_DONE = 0x00000001;
        private const int TIME_SAMPLES = 0x0002;

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX
        {
            public short wFormatTag;
            public short nChannels;
            public int nSamplesPerSec;
            public int nAvgBytesPerSec;
            public short nBlockAlign;
            public short wBitsPerSample;
            public short cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public int dwBufferLength;
            public int dwBytesRecorded;
            public IntPtr dwUser;
            public int dwFlags;
            public int dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        // MMTIME: 4 bayt tür + 8 baytlık birlik (TIME_SAMPLES'ta ilk 4 bayt örnek sayısı)
        [StructLayout(LayoutKind.Explicit, Size = 12)]
        private struct MMTIME
        {
            [FieldOffset(0)] public int wType;
            [FieldOffset(4)] public uint u;
        }

        [DllImport("winmm.dll")] private static extern int waveOutGetNumDevs();
        [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr hwo, int uDeviceID, ref WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, int fdwOpen);
        [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr hwo, IntPtr pwh, int cbwh);
        [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, int cbwh);
        [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr hwo, IntPtr pwh, int cbwh);
        [DllImport("winmm.dll")] private static extern int waveOutPause(IntPtr hwo);
        [DllImport("winmm.dll")] private static extern int waveOutRestart(IntPtr hwo);
        [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr hwo);
        [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr hwo);
        [DllImport("winmm.dll")] private static extern int waveOutGetPosition(IntPtr hwo, ref MMTIME pmmt, int cbmmt);
    }
}
