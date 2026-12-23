using System;
using System.Collections.Generic;
using MyProject.UI.Controls;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Bir denetçideki kaydırıcı satırlarının "Göster" (▷) düğmeleri: düğmeyi kurar, basılınca süpürmeyi açıp kapatır,
    /// sürerken satırda gezen değeri yazar (kaydırıcının Value'su DEĞİŞMEZ) ve durunca görünümü geri alır.
    /// Hedefi (ne gezdirilecek) denetçi verir; gezdirmenin kendisi paylaşılan <see cref="ParamSweep"/>'tedir.
    /// </summary>
    internal sealed class SliderSweeps
    {
        private sealed class Entry
        {
            public ScrubSlider Slider;
            public IconButton Button;
            public Func<SweepTarget> Target;
            public Func<bool> CanShow;   // null = kaydırıcı açık olduğu sürece
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private ParamSweep _sweep;
        private Entry _running;

        private static string Tip => UiText.T("params.sweepTip");
        private static string StopTip => UiText.T("params.sweepStopTip");

        /// <summary>Kaydırıcının düğmesi (satıra yerleştirmek çağıranın işi).</summary>
        public IconButton Add(ScrubSlider slider, Func<SweepTarget> target, Func<bool> canShow = null)
        {
            var entry = new Entry { Slider = slider, Target = target, CanShow = canShow };
            entry.Button = new IconButton { Small = true, Faint = true, Glyph = IconGlyphs.Sweep, ToolTipText = Tip, TabStop = false, AccessibleName = UiText.F("insp.sweepName", slider.Label) };
            entry.Button.Click += (s, e) => Toggle(entry);
            slider.InteractionStarted += (s, e) => Stop();
            slider.EnabledChanged += (s, e) => SyncEnabled(entry);
            _entries.Add(entry);
            SyncEnabled(entry);
            return entry.Button;
        }

        public void Attach(ParamSweep sweep)
        {
            _sweep = sweep;
            if (sweep != null) sweep.Stopped += (s, e) => ClearVisual();
        }

        /// <summary>Paylaşılan süpürmeyi durdurur (seçim değişti, kullanıcı bir satıra dokundu).</summary>
        public void Stop()
        {
            if (_sweep != null) _sweep.Stop();
        }

        /// <summary>Denetçi değerleri yeniden yükledikten sonra: koşulu değişen düğmeler açılır/kapanır.</summary>
        public void Refresh()
        {
            foreach (Entry e in _entries) SyncEnabled(e);
        }

        /// <summary>Kaydırıcının düğmesi (test).</summary>
        public IconButton ButtonFor(ScrubSlider slider)
        {
            foreach (Entry e in _entries) if (e.Slider == slider) return e.Button;
            return null;
        }

        private static void SyncEnabled(Entry e)
        {
            e.Button.Enabled = e.Slider.Enabled && (e.CanShow == null || e.CanShow());
        }

        private void Toggle(Entry entry)
        {
            if (_sweep == null) return;
            SweepTarget target = entry.Target();
            if (target == null) return;
            _sweep.Toggle(target, v => Show(entry, v));
        }

        private void Show(Entry entry, double value)
        {
            if (_running != entry)
            {
                ClearVisual();
                _running = entry;
                entry.Button.SetIcon(IconGlyphs.Stop, StopTip);
                entry.Button.Checked = true;
            }
            entry.Slider.PreviewValue = value;
        }

        private void ClearVisual()
        {
            if (_running == null) return;
            _running.Slider.PreviewValue = double.NaN;
            _running.Button.SetIcon(IconGlyphs.Sweep, Tip);
            _running.Button.Checked = false;
            _running = null;
        }
    }
}
