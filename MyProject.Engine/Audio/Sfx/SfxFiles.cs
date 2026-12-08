using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Medyanın KODLA üretildiğini söyleyen kayıt (belgede medyanın "synth" alanı): dosya silinirse ya da proje başka makineye taşınırsa
    /// aynı ses tür + ayar + tohumdan yeniden üretilir. Ayarlar eksiksiz yazılır (varsayılanlar değişse de aynı ses çıkar).
    /// </summary>
    public sealed class SynthSpec
    {
        public string Kind { get; set; }
        public SortedDictionary<string, double> Params { get; set; } = new SortedDictionary<string, double>(StringComparer.Ordinal);
        public int Seed { get; set; }

        public SynthSpec Clone()
        {
            return new SynthSpec { Kind = Kind, Seed = Seed, Params = new SortedDictionary<string, double>(Params, StringComparer.Ordinal) };
        }

        public bool SameAs(SynthSpec o)
        {
            return o != null && Kind == o.Kind && Seed == o.Seed && Params.Count == o.Params.Count && Params.All(kv => { double v; return o.Params.TryGetValue(kv.Key, out v) && v == kv.Value; });
        }

        public JObject ToJson()
        {
            var ps = new JObject();
            foreach (KeyValuePair<string, double> kv in Params) ps[kv.Key] = Suggest.NumToken(kv.Value);
            return new JObject { ["kind"] = Kind, ["params"] = ps, ["seed"] = Seed };
        }
    }
}

namespace MyProject.Engine.Audio.Sfx
{
    /// <summary>
    /// Üretilen ses dosyaları: önbellek klasörü, WAV yazma (önce ".part", sonra taşı: yarım dosya gerçek adıyla kalmaz; iki iş parçacığı aynı sesi
    /// yazsa bile içerik bayt bayt aynıdır, kazanan fark etmez) ve "synth" alanlı medya için eksik dosyayı yeniden üretme.
    /// </summary>
    public static class SfxFiles
    {
        private static string _cacheDirectory;

        /// <summary>Üretilen WAV'ların klasörü. Varsayılan: %LOCALAPPDATA%\VideoEfektEditoru\sfx. Testler/telefon kendi klasörünü atar.</summary>
        public static string CacheDirectory
        {
            get
            {
                if (_cacheDirectory != null) return _cacheDirectory;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoEfektEditoru", "sfx");
            }
            set { _cacheDirectory = value; }
        }

        /// <summary>Sesin önbellekteki tam yolu (dosya yoksa üretilmez).</summary>
        public static string PathFor(string kind, IDictionary<string, double> prms, int seed)
        {
            return Path.Combine(CacheDirectory, SfxLibrary.CacheKey(kind, prms, seed) + ".wav");
        }

        /// <summary>Ses önbellekte varsa yolunu verir, yoksa üretip yazar. Hata olursa null + Türkçe neden.</summary>
        public static string Ensure(string kind, IDictionary<string, double> prms, int seed, out string error)
        {
            string path = PathFor(kind, prms, seed);
            error = WriteIfMissing(path, kind, prms, seed);
            return error == null ? path : null;
        }

        /// <summary>
        /// "synth" alanı olan medyanın dosyası yoksa aynı yere yeniden üretir (IAudioSource kancası). Dosya varsa ya da medya kodla üretilmemişse hiçbir şey yapmaz.
        /// Dönüş: hata metni ya da null.
        /// </summary>
        public static string Restore(MediaRef media)
        {
            if (media == null || media.Synth == null || string.IsNullOrEmpty(media.Path)) return null;
            return WriteIfMissing(media.Path, media.Synth.Kind, media.Synth.Params, media.Synth.Seed);
        }

        private static string WriteIfMissing(string path, string kind, IDictionary<string, double> prms, int seed)
        {
            try
            {
                if (File.Exists(path)) return null;
                EngineError bad = SfxLibrary.Validate(kind, prms, null);
                if (bad != null) return "Ses efekti yeniden üretilemedi: " + bad.Message;
                float[] samples = SfxLibrary.Render(kind, prms, seed);
                string dir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string part = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part";
                WriteWav(part, samples);
                try { File.Move(part, path); }
                catch (IOException)
                {
                    // başka iş parçacığı aynı dosyayı az önce taşıdı: içerik aynı, bizimkini at
                    try { File.Delete(part); } catch (IOException) { }
                    if (!File.Exists(path)) throw;
                }
                return null;
            }
            catch (Exception ex)
            {
                return "Ses efekti dosyası yazılamadı (" + path + "): " + ex.Message;
            }
        }

        /// <summary>Araya geçmeli stereo kayan nokta örnekleri → 48 kHz, 16 bit PCM stereo WAV (tepe zaten −1 dBFS'te; kırpma olmaz).</summary>
        public static void WriteWav(string path, float[] interleavedStereo)
        {
            int frames = interleavedStereo.Length / 2;
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var w = new BinaryWriter(fs, new System.Text.UTF8Encoding(false)))
            {
                int dataBytes = frames * 4;
                w.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                w.Write(36 + dataBytes);
                w.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                w.Write(16);
                w.Write((short)1);                  // PCM
                w.Write((short)2);                  // stereo
                w.Write(SfxLibrary.SampleRate);
                w.Write(SfxLibrary.SampleRate * 4);
                w.Write((short)4);
                w.Write((short)16);
                w.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                w.Write(dataBytes);
                for (int i = 0; i < interleavedStereo.Length; i++)
                {
                    double v = Math.Round(interleavedStereo[i] * 32768.0);
                    if (v > 32767) v = 32767;
                    if (v < -32768) v = -32768;
                    w.Write((short)v);
                }
            }
        }
    }
}
