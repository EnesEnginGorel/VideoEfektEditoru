using System;
using System.Collections.Generic;
using System.Threading;

namespace MyProject.Engine.Render
{
    // G89: kombo kartı. Kombonun bütün katmanları (efekt + yazı) editörle AYNI çizim yolundan (Compositor) geçer; zemin, kullanıcının videosunun karesidir.
    public sealed partial class ThumbnailRenderer
    {
        /// <summary>Kartta oynayan döngünün en uzun hali.</summary>
        public const int ComboLoopMaxMs = 3000;
        private const int ComboFirstFrames = 4;   // döngünün ilk parçası: ~270 ms'lik oynatma, gerisi o sırada çizilir

        private Compositor _combos;               // yalnız render iş parçacığında; ilk istekte kurulur
        private volatile string _loopWanted;      // en son istenen döngünün anahtarı

        /// <summary>Kartın döngüsüne artık gerek yok (fare çıktı): bekleyen istek silinir, çizilmekte olan yarıda bırakılır.</summary>
        public void CancelLoop(string key)
        {
            lock (_gate)
            {
                string pending = (key ?? string.Empty) + "|L";
                if (_pending.Remove(pending)) _order.Remove(pending);
                if (_loopWanted == key) _loopWanted = null;
            }
        }

        private ThumbnailResult RenderCombo(ThumbnailRequest req)
        {
            try
            {
                int w = Math.Max(2, req.Width), h = Math.Max(2, req.Height);
                ComboParseResult combo = ComboContent.Parse(req.Combo);
                if (!combo.Ok) return Fail(req, OneLine(combo.Errors[0]));
                ProjectDocument doc = combo.Document;
                doc.Canvas.Width = w;
                doc.Canvas.Height = h;
                doc.Tracks.RemoveAll(t => t.Kind == ProjectDocument.AudioKind);   // ses kartta çalmaz
                long duration = ComboContent.DurationMs(doc);
                if (doc.Tracks.Exists(t => t.Items.Exists(e => e.UntilEnd)))
                {
                    doc.Canvas.DurationMs = duration;   // "sona kadar" efekt, kartta kombonun sonuna kadar sürer
                    doc.ResolveUntilEnd();
                }

                byte[] sample;
                if (req.Source != null)
                {
                    string sourceError;
                    sample = SourceSampleOf(req.Source, w, h, out sourceError);
                    if (sample == null) return Fail(req, sourceError, true);
                }
                else sample = SampleOf(w, h);

                if (_combos == null) _combos = new Compositor(_effects) { Media = _media };
                _combos.BaseFrame = sample;
                RenderPrepareResult prep = _combos.Prepare(doc, w, h);
                // Silinmiş bir efekt kartı karartmaz: kalan katmanlar çizilir. Hiçbiri çizilemiyorsa neden yazılır.
                bool hasText = doc.Tracks.Exists(t => t.Texts.Count > 0);
                if (!prep.Ok && prep.ActiveItemCount == 0 && !hasText) return Fail(req, OneLine(prep.Errors[0]));

                if (!req.Loop)
                    return Done(req, w, h, new List<byte[]> { StrongestFrame(doc, sample, w, h) }, 0, false);

                long length = Math.Min(duration + LoopTailMs, ComboLoopMaxMs);
                int n = Math.Max(LoopMinFrames, (int)Math.Round(length * LoopFps / 1000.0, MidpointRounding.AwayFromZero));
                var frames = new List<byte[]>(n);
                for (int i = 0; i < n; i++)
                {
                    if (_stop || _loopWanted != req.Key) return null;
                    frames.Add(ComboFrame(w, h, (long)Math.Round(i * 1000.0 / LoopFps, MidpointRounding.AwayFromZero)));
                    if (frames.Count == ComboFirstFrames && n > ComboFirstFrames)
                        RaiseReady(Done(req, w, h, new List<byte[]>(frames), 67, true));
                }
                return Done(req, w, h, frames, 67, false);
            }
            catch (Exception ex)
            {
                return Fail(req, "Küçük resim çizilemedi: " + OneLine(ex.Message));
            }
        }

        private static ThumbnailResult Done(ThumbnailRequest req, int w, int h, IList<byte[]> frames, int interval, bool partial)
        {
            return new ThumbnailResult { Key = req.Key, Loop = req.Loop, Width = w, Height = h, Frames = frames, FrameIntervalMs = interval, Partial = partial };
        }

        private byte[] ComboFrame(int w, int h, long ms)
        {
            var frame = new byte[w * h * 4];
            _combos.RenderFrame(frame, ms);
            return frame;
        }

        /// <summary>
        /// Durağan kare = kombonun en güçlü anı. Aday anlar çizilir ve puanlanır:
        ///   puan = (orijinal kareden ortalama fark) × (karedeki ayrıntı / orijinaldeki ayrıntı, en çok 1)
        /// İkinci çarpan bembeyaz (flaşın tepesi) ya da simsiyah kareyi eler: çok farklıdır ama içinde görülecek bir şey kalmamıştır.
        /// Aynı kombo + aynı zemin = aynı kare; eşitlikte erken an kazanır.
        /// </summary>
        private byte[] StrongestFrame(ProjectDocument doc, byte[] sample, int w, int h)
        {
            double sampleDetail = Math.Max(1.0, Detail(sample, w, h));
            byte[] best = null;
            double bestScore = -1;
            foreach (long ms in ComboContent.StrongMoments(doc))
            {
                byte[] frame = ComboFrame(w, h, ms);
                long diff = 0;
                for (int i = 0; i < frame.Length; i++) diff += Math.Abs(frame[i] - sample[i]);
                double score = (double)diff / frame.Length * Math.Min(1.0, Detail(frame, w, h) / sampleDetail);
                if (score > bestScore) { bestScore = score; best = frame; }
            }
            return best;
        }

        /// <summary>Ayrıntı ölçüsü: yatay komşu piksellerin yeşil kanaldaki ortalama farkı (düz renkte 0).</summary>
        private static double Detail(byte[] bgra, int w, int h)
        {
            long sum = 0;
            for (int y = 0; y < h; y++)
                for (int x = 1, i = (y * w + 1) * 4 + 1; x < w; x++, i += 4) sum += Math.Abs(bgra[i] - bgra[i - 4]);
            return (double)sum / (w * h);
        }
    }
}
