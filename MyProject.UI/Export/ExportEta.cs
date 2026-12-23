using System;
using System.Collections.Generic;

namespace MyProject.UI.Export
{
    /// <summary>
    /// Kalan süre tahmini (formdan bağımsız, test edilebilir). Fikir: şimdiye kadar p oranı işi elapsed sürede yaptıysak,
    /// kalan (1-p) oranı elapsed*(1-p)/p sürer. Tek ölçüm oynak olduğu için son 5 ölçümün ortalaması alınır.
    /// </summary>
    public sealed class ExportEta
    {
        /// <summary>Bu orana kadar tahmin verilmez (çok erken, ölçüm güvenilmez).</summary>
        public const double MinProgress = 0.03;
        private const int WindowSize = 5;

        private readonly Queue<double> _recent = new Queue<double>();

        /// <summary>Son hesaplanan kalan süre; henüz tahmin yoksa null.</summary>
        public TimeSpan? Remaining { get; private set; }

        /// <summary>"01:12 kaldı" ya da erken aşamada "hesaplanıyor…".</summary>
        public string Text
        {
            get { return Remaining.HasValue ? UiText.F("export.etaLeft", Format(Remaining.Value)) : UiText.T("export.etaCalculating"); }
        }

        /// <summary>Yeni ölçümü ekler ve kalan süreyi döndürür (ilk %3'te null = hesaplanıyor).</summary>
        public TimeSpan? Update(double progress, TimeSpan elapsed)
        {
            if (progress < MinProgress || elapsed <= TimeSpan.Zero)
            {
                Remaining = null;
                return null;
            }
            if (progress > 1.0) progress = 1.0;

            // Bu ölçümün kalan süre tahmini
            double estimate = elapsed.TotalSeconds * (1.0 - progress) / progress;
            _recent.Enqueue(estimate);
            while (_recent.Count > WindowSize) _recent.Dequeue();

            double sum = 0;
            foreach (double v in _recent) sum += v;
            Remaining = TimeSpan.FromSeconds(sum / _recent.Count);
            return Remaining;
        }

        /// <summary>dd:ss ("01:12"); bir saati aşarsa "h:mm:ss".</summary>
        public static string Format(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            int totalSeconds = (int)Math.Round(t.TotalSeconds);
            int h = totalSeconds / 3600;
            int m = (totalSeconds % 3600) / 60;
            int s = totalSeconds % 60;
            return h > 0
                ? h + ":" + m.ToString("00") + ":" + s.ToString("00")
                : m.ToString("00") + ":" + s.ToString("00");
        }
    }
}
