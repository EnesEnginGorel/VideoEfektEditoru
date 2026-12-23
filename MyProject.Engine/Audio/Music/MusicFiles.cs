using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.IO;
using MyProject.Engine.Analysis;
using MyProject.Engine.Audio.Sfx;

namespace MyProject.Engine.Audio.Music
{
    /// <summary>
    /// Üretilen müzik dosyaları: ses efektleriyle aynı önbellek klasörü (<see cref="SfxFiles.CacheDirectory"/>), aynı ".part → taşı" yazımı.
    /// WAV'ın yanına kesin analiz (<c>.analysis.json</c>) da yazılır: vuruşlar, bölümler ve drop'lar besteden gelir.
    /// </summary>
    public static class MusicFiles
    {
        /// <summary>Parçanın önbellekteki tam yolu (dosya yoksa üretilmez).</summary>
        public static string PathFor(string style, IDictionary<string, double> prms, int seed)
        {
            return Path.Combine(SfxFiles.CacheDirectory, MusicCatalog.CacheKey(style, prms, seed) + ".wav");
        }

        /// <summary>Parça önbellekte varsa yolunu verir, yoksa üretir; analiz dosyası da hazır olur. Hata olursa null + Türkçe neden.</summary>
        public static string Ensure(string style, IDictionary<string, double> prms, int seed, out string error)
        {
            MessageText why;
            string path = TryEnsure(style, prms, seed, out why);
            error = why == null ? null : why.Text;
            return path;
        }

        /// <summary>Ensure'un çeviri anahtarlı hatası olanı.</summary>
        internal static string TryEnsure(string style, IDictionary<string, double> prms, int seed, out MessageText error)
        {
            string path = PathFor(style, prms, seed);
            error = WriteText(path, style, prms, seed);
            return error == null ? path : null;
        }

        /// <summary>
        /// WAV yoksa üretip <paramref name="path"/>'e yazar; analiz dosyası yoksa ya da bayatsa besteden yeniden yazar.
        /// Dönüş: hata metni ya da null.
        /// </summary>
        public static string Write(string path, string style, IDictionary<string, double> prms, int seed)
        {
            MessageText error = WriteText(path, style, prms, seed);
            return error == null ? null : error.Text;
        }

        private static MessageText WriteText(string path, string style, IDictionary<string, double> prms, int seed)
        {
            try
            {
                EngineError bad = MusicCatalog.Validate(style, prms, null);
                if (bad != null) return Msg.T("engine.music.couldNotGenerate", "Müzik üretilemedi: {0}", bad.MessageText);
                float[] samples = null;
                if (!File.Exists(path))
                {
                    samples = MusicSynth.Render(style, prms, seed).Samples;
                    SfxFiles.WriteWavSafely(path, samples);
                }
                else
                {
                    // "exact" işareti olmayan analiz (eski sürümün yazdığı ya da sesten tahmin edilmiş) besteden yeniden yazılır
                    MediaAnalysis cached = AnalysisCache.TryLoad(path);
                    if (cached != null && cached.Exact) return null;
                }
                if (samples == null) samples = WavFileAudioSource.ReadPcm16Stereo(path);
                AnalysisCache.SaveFor(path, MusicAnalysis.Build(MusicScore.Compose(style, prms, seed), samples));
                return null;
            }
            catch (Exception ex)
            {
                return Msg.T("engine.music.couldNotWriteTheFile", "Müzik dosyası yazılamadı ({0}): {1}", path, ex.Message);
            }
        }

        /// <summary>Belgedeki müzik medyasının eksik dosyasını (ve analizini) aynı yere yeniden üretir. Dönüş: hata ya da null.</summary>
        public static string Restore(MediaRef media)
        {
            if (media == null || media.Synth == null || string.IsNullOrEmpty(media.Path)) return null;
            if (File.Exists(media.Path)) return null;
            return Write(media.Path, media.Synth.Kind, media.Synth.Params, media.Synth.Seed);
        }

        /// <summary>
        /// Müzik medyasının kesin analizi: önbellekteki geçerliyse o, değilse (dosya başka makineden geldi, analiz sürümü değişti…)
        /// besteden yeniden yazılır. Sesten vuruş TAHMİN EDİLMEZ. Alınamazsa null + neden.
        /// </summary>
        public static MediaAnalysis Analysis(MediaRef media, out string error)
        {
            MessageText why;
            MediaAnalysis analysis = AnalysisOf(media, out why);
            error = why == null ? null : why.Text;
            return analysis;
        }

        internal static MediaAnalysis AnalysisOf(MediaRef media, out MessageText error)
        {
            error = WriteText(media.Path, media.Synth.Kind, media.Synth.Params, media.Synth.Seed);
            return error == null ? AnalysisCache.TryLoad(media.Path) : null;
        }
    }
}
