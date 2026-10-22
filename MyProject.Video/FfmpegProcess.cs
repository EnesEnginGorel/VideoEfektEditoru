using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace MyProject.Video
{
    /// <summary>ffmpeg/ffprobe sürecini başlatan küçük yardımcı: yönlendirmeler, asenkron stderr, Job Object.</summary>
    internal sealed class FfmpegProcess : IDisposable
    {
        // stderr sınırsız büyümesin (hata mesajı için son kısım yeterli)
        private const int MaxStderrChars = 64 * 1024;

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private readonly StringBuilder _stderr = new StringBuilder();
        private bool _disposed;

        public Process Process { get; private set; }

        /// <summary>Şimdiye kadar toplanan stderr metni.</summary>
        public string Stderr
        {
            get { lock (_stderr) return _stderr.ToString(); }
        }

        private FfmpegProcess() { }

        public static FfmpegProcess Start(string exePath, string arguments, bool redirectStdin, bool redirectStdout)
        {
            var psi = new ProcessStartInfo(exePath, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = redirectStdin,
                RedirectStandardOutput = redirectStdout,
                RedirectStandardError = true,
                // ffmpeg metinleri UTF-8 yazar; varsayılan kod sayfası makineye göre değişir (Türkçe karakterli yol/meta veri bozulmasın)
                StandardErrorEncoding = Utf8NoBom
            };
            if (redirectStdout) psi.StandardOutputEncoding = Utf8NoBom;

            var result = new FfmpegProcess();
            var process = new Process { StartInfo = psi, EnableRaisingEvents = false };
            result.Process = process;
            process.ErrorDataReceived += result.OnErrorData;

            try
            {
                process.Start();
            }
            catch (Win32Exception ex)
            {
                process.Dispose();
                throw new InvalidOperationException(
                    "Süreç başlatılamadı: " + exePath + " (" + ex.Message + "). ffmpeg kurulu mu? Kurulum: winget install Gyan.FFmpeg", ex);
            }

            ChildProcessJob.Assign(process); // başarısızsa yalnız ChildProcessJob.LastError'a yazılır
            PowerThrottling.DisableFor(process); // ffmpeg çocuğu da arka planda kısılmasın (başarısızsa yok sayılır)

            // stderr ASENKRON okunmalı: okunmazsa boru tamponu dolar ve ffmpeg yazarken kilitlenir
            process.BeginErrorReadLine();
            return result;
        }

        /// <summary>Süreci sonuna kadar çalıştırır; stdout metnini, stderr metnini ve çıkış kodunu döndürür (ffprobe için).</summary>
        public static ProcessOutput RunToEnd(string exePath, string arguments)
        {
            using (FfmpegProcess p = Start(exePath, arguments, false, true))
            {
                string stdout = p.Process.StandardOutput.ReadToEnd();
                p.Process.WaitForExit(); // parametresiz: asenkron stderr'in bitmesini de bekler
                return new ProcessOutput(p.Process.ExitCode, stdout, p.Stderr);
            }
        }

        /// <summary>
        /// .NET Framework tuzağı: Process.StandardInput ilk yazımda/kapanışta akışa UTF-8 BOM (3 bayt) ekler.
        /// Ham video akışında bu 3 bayt tüm kareleri kaydırır ve ffmpeg "Packet too small" der.
        /// Süreç BAŞLATILMADAN ÖNCE giriş kodlamasını BOM'suz yapıyoruz ki StandardInput BOM yazmasın.
        /// </summary>
        public static void UseStdinWithoutBom()
        {
            try
            {
                Console.InputEncoding = new UTF8Encoding(false);
            }
            catch (System.IO.IOException)
            {
                // Konsolu olmayan (WinForms) uygulamada ayarlanamayabilir; ham kareler yine BaseStream'den yazılır
            }
        }

        public static string Quote(string path)
        {
            return "\"" + path + "\"";
        }

        public static string Inv(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private void OnErrorData(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            lock (_stderr)
            {
                if (_stderr.Length >= MaxStderrChars) return;
                _stderr.AppendLine(e.Data);
            }
        }

        /// <summary>Süreç hâlâ çalışıyorsa öldürür (zaten bitmişse sessizce geçer).</summary>
        public void Kill()
        {
            try
            {
                if (!Process.HasExited) Process.Kill();
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Kill();
            try { Process.WaitForExit(2000); } catch (InvalidOperationException) { }
            Process.Dispose();
        }
    }

    internal sealed class ProcessOutput
    {
        public int ExitCode { get; private set; }
        public string Stdout { get; private set; }
        public string Stderr { get; private set; }

        public ProcessOutput(int exitCode, string stdout, string stderr)
        {
            ExitCode = exitCode;
            Stdout = stdout;
            Stderr = stderr;
        }
    }
}
