using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using MyProject.Video;

namespace MyProject.Engine
{
    /// <summary>Bir öğenin kare ızgarasındaki yeri: [StartFrame, EndFrame) karelerinde çizilir.</summary>
    public struct FrameSpan
    {
        public long StartFrame;
        public long EndFrame;
        /// <summary>Öğenin 0. anı, PROJE zamanında ms: StartFrame'in anı (başlangıç zaten tam kareye denkse belgedeki ms'nin kendisi).</summary>
        public double OriginMs;
        public bool Contains(long frame) { return frame >= StartFrame && frame < EndFrame; }
    }

    /// <summary>
    /// G100: tamsayı ms ↔ kare. Belgede zaman tamsayı ms'dir, 30 fps'te kareler ise 0; 33,33; 66,67… ms'dedir. "67 ms'de başla, 33 ms sür" diyen
    /// tek karelik efekt düz karşılaştırmada hiçbir kareye denk gelmez (66,67 &lt; 67 ve 100 ≥ 100) ve sessizce kaybolur.
    ///
    /// Kural (efekt, klip efekti, klip, yazı, keyframe, vuruş sinyali: hepsi aynı):
    ///   • başlangıç ve bitiş EN YAKIN kareye oturur (TimeMap.FrameAtMs). Uç uca iki öğenin ortak ms'si aynı kareye oturur: arada boş ya da çift kare olmaz.
    ///   • süresi 0'dan büyük öğe en az bir karede görünür. Klip/yazıda bu kare komşudan alınır (aynı izde tek karede iki klip çizilmez);
    ///     komşunun da tek karesi varsa o kare onundur.
    ///   • yerel zaman (zarf, keyframe, kaynak) oturan başlangıçtan ölçülür: ilk karede tam 0'dır, zarfın tepesi kaçmaz.
    /// ms'si tam kareye denk belgede bütün hesaplar eskisiyle bit bit aynıdır.
    ///
    /// Belge başına bir kez kurulur (Prepare); belge değişirse yenisi kurulur.
    /// </summary>
    public sealed class FrameGrid
    {
        private sealed class ByReference : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) { return ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }

        private readonly Dictionary<object, FrameSpan> _spans = new Dictionary<object, FrameSpan>(new ByReference());
        // Kısa komşusuna bir karesini veren klip/yazı: o karede çizilmez
        private readonly Dictionary<object, HashSet<long>> _yielded = new Dictionary<object, HashSet<long>>(new ByReference());
        private readonly Dictionary<object, double[]> _keyTimes = new Dictionary<object, double[]>(new ByReference());

        public FrameRate Fps { get; private set; }
        /// <summary>Projenin kare sayısı (dışa aktarmanın yazdığı): son geçerli kare FrameCount − 1.</summary>
        public long FrameCount { get; private set; }

        public FrameGrid(ProjectDocument doc, FrameRate fps)
        {
            Fps = fps;
            long duration = Timeline.ProjectDurationMs(doc);
            // Boş projede (yalnız efekt denemesi) sınır yok
            FrameCount = duration > 0 ? CountFrames(fps, duration) : long.MaxValue;

            foreach (Track t in doc.Tracks)
            {
                foreach (EffectItem e in t.Items)
                {
                    FrameSpan s = Snap(e.StartMs, e.StartMs + e.Envelope.TotalMs, 0, FrameCount, duration);
                    _spans[e] = s;
                    AddKeys(e, e.StartMs, s, 0);
                }
                AddRow(t.Clips.Select(c => new Row { Item = c, StartMs = c.StartMs, EndMs = Timeline.ClipEndMs(c) }));
                AddRow(t.Texts.Select(x => new Row { Item = x, StartMs = x.StartMs, EndMs = x.StartMs + x.DurationMs }));
                foreach (TextItem x in t.Texts) AddKeys(x, x.StartMs, _spans[x], 0);
                foreach (ClipItem c in t.Clips)
                {
                    FrameSpan cs = _spans[c];
                    AddKeys(c, c.StartMs, cs, 0);
                    if (c.Generator != null) { _spans[c.Generator] = cs; AddKeys(c.Generator, c.StartMs, cs, 0); }
                    if (c.Effects == null) continue;
                    foreach (EffectItem e in c.Effects)
                    {
                        // Klip efekti PROJE anına göre oturur (kullanıcının zaman çizgisinde gördüğü yer), zamanı ise klibin yerelinde tutulur
                        long at = c.StartMs + e.StartMs;
                        FrameSpan s = Snap(at, at + e.Envelope.TotalMs, cs.StartFrame, cs.EndFrame, Timeline.ClipEndMs(c));
                        s.OriginMs = Local(s.StartFrame, cs.OriginMs, cs.StartFrame);
                        _spans[e] = s;
                        AddKeys(e, at, cs, s.OriginMs);
                    }
                }
            }
            AddKeys(doc.Camera, 0, new FrameSpan(), 0);
        }

        public static long CountFrames(FrameRate fps, long durationMs)
        {
            return Math.Max(1, TimeMap.FrameAtMs(fps, durationMs));
        }

        /// <summary>atMs anının karesi, projenin son karesine kıstırılmış ("--at son ms" dışa aktarmada olmayan bir kareyi istemesin).</summary>
        public static long FrameWithin(FrameRate fps, long atMs, long durationMs)
        {
            return Math.Min(TimeMap.FrameAtMs(fps, atMs), CountFrames(fps, durationMs) - 1);
        }

        /// <summary>ms'nin oturduğu karenin anı; ms zaten tam karedeyse ms'nin kendisi.</summary>
        public double SnapMs(long ms) { return TimeMap.MsOfFrame(Fps, TimeMap.FrameAtMs(Fps, ms)); }

        /// <summary>Öğenin kareleri. Klip efektinde OriginMs klibin yerel zamanındadır. Belgede olmayan öğe için boş aralık.</summary>
        public FrameSpan Of(object item)
        {
            FrameSpan s;
            return _spans.TryGetValue(item, out s) ? s : new FrameSpan();
        }

        /// <summary>Klip ya da yazı bu karede çizilir mi (aralığında mı ve karesini kısa komşusuna vermemiş mi)?</summary>
        public bool IsShown(object item, long frame)
        {
            if (!Of(item).Contains(frame)) return false;
            HashSet<long> given;
            return !_yielded.TryGetValue(item, out given) || !given.Contains(frame);
        }

        /// <summary>Karenin; efekt izi efektinin, klibin ya da yazının başına göre zamanı (ms; öğe başlamadıysa eksi). İlk karesinde TAM 0.</summary>
        public double LocalMs(object item, long frame)
        {
            FrameSpan s = Of(item);
            return Local(frame, s.OriginMs, s.StartFrame);
        }

        /// <summary>Bir anahtar listesinin kareye oturmuş zamanları (sahibinin yerel zamanında); liste ızgarada yoksa null.</summary>
        internal double[] KeyTimes(List<Keyframe> keys)
        {
            double[] t;
            return _keyTimes.TryGetValue(keys, out t) ? t : null;
        }

        // ---------------------------------------------------------------- kurulum

        private sealed class Row
        {
            public object Item;
            public long StartMs, EndMs;
        }

        // Başlangıcı tam kareye denk öğede eski ifade (kare anı − başlangıç) aynen: bit bit aynı sonuç. Değilse kare farkından: ilk karede tam 0.
        private double Local(long frame, double originMs, long originFrame)
        {
            return originMs == Math.Floor(originMs) ? TimeMap.MsOfFrame(Fps, frame) - originMs : TimeMap.MsOfFrame(Fps, frame - originFrame);
        }

        private FrameSpan Snap(long startMs, long endMs, long firstFrame, long endFrame, long limitMs)
        {
            long s = TimeMap.FrameAtMs(Fps, startMs), e = TimeMap.FrameAtMs(Fps, endMs);
            // Sona (limitMs) yarım kareden yakın başlayan öğe son kareye çekilir (yoksa hiçbir karede görünmezdi)
            if (startMs < endMs && startMs < limitMs && s >= endFrame) s = Math.Max(firstFrame, endFrame - 1);
            if (startMs < endMs && e <= s) e = s + 1;
            return new FrameSpan { StartFrame = s, EndFrame = Math.Max(s, e), OriginMs = TimeMap.MsOfFrame(Fps, s) };
        }

        /// <summary>Bir izin klipleri (ya da yazıları): yarım kareden kısa olduğu için sıfır kareye düşenlere komşudan bir kare verir.</summary>
        private void AddRow(IEnumerable<Row> rows)
        {
            List<Row> list = rows.ToList();
            var empty = new List<Row>();
            foreach (Row r in list)
            {
                long s = TimeMap.FrameAtMs(Fps, r.StartMs), e = TimeMap.FrameAtMs(Fps, r.EndMs);
                if (e <= s && r.EndMs > r.StartMs) empty.Add(r);
                _spans[r.Item] = new FrameSpan { StartFrame = s, EndFrame = Math.Max(s, e), OriginMs = TimeMap.MsOfFrame(Fps, s) };
            }
            foreach (Row r in empty.OrderBy(x => x.StartMs))
            {
                long f = Math.Min(_spans[r.Item].StartFrame, Math.Max(0, FrameCount - 1));
                List<Row> owners = list.Where(o => !ReferenceEquals(o, r) && IsShown(o.Item, f)).ToList();
                if (owners.Any(o => ShownFrames(o.Item) <= 1)) continue;   // komşunun tek karesi: ondan alınmaz
                foreach (Row o in owners)
                {
                    HashSet<long> given;
                    if (!_yielded.TryGetValue(o.Item, out given)) _yielded[o.Item] = given = new HashSet<long>();
                    given.Add(f);
                }
                _spans[r.Item] = new FrameSpan { StartFrame = f, EndFrame = f + 1, OriginMs = TimeMap.MsOfFrame(Fps, f) };
            }
        }

        private long ShownFrames(object item)
        {
            FrameSpan s = Of(item);
            HashSet<long> given;
            return s.EndFrame - s.StartFrame - (_yielded.TryGetValue(item, out given) ? given.Count : 0);
        }

        /// <summary>
        /// Anahtarlar da en yakın kareye oturur: 67 ms'deki "step" anahtarı 30 fps'te 2. karede (66,67 ms) etkili olur, bir kare geç kalmaz.
        /// Hız ve ses düzeyi anahtarları oturtulmaz: onlar süre hesabına ve sese (örnek hassasiyetinde) girer.
        /// </summary>
        private void AddKeys(IAnimatable owner, long ownerStartMs, FrameSpan origin, double offsetMs)
        {
            foreach (KeyValuePair<string, List<Keyframe>> kv in owner.Animations)
            {
                if (kv.Key == "speed" || kv.Key == "volume") continue;
                var times = new double[kv.Value.Count];
                for (int i = 0; i < times.Length; i++)
                    times[i] = Local(TimeMap.FrameAtMs(Fps, ownerStartMs + kv.Value[i].TMs), origin.OriginMs, origin.StartFrame) - offsetMs;
                _keyTimes[kv.Value] = times;
            }
        }
    }
}
