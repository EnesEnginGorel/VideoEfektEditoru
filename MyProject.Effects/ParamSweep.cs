using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;

namespace MyProject.Effects
{
    /// <summary>Bir sayı parametresinin aralık taramasının sonucu.</summary>
    public sealed class ParamSweepResult
    {
        public string Name { get; internal set; }
        /// <summary>Denenen değerler (küçükten büyüğe).</summary>
        public double[] Values { get; internal set; }
        /// <summary>Ardışık değerlerin kareleri arasındaki ortalama mutlak fark (0..255).</summary>
        public double[] Diffs { get; internal set; }

        /// <summary>Hiçbir adımda görüntü değişmedi.</summary>
        public bool Inactive { get { return Diffs.All(d => d == 0); } }

        /// <summary>Adım "ölü": fark, en büyük adımın %2'sinden küçük.</summary>
        private bool IsDead(int i) { return Diffs[i] <= Diffs.Max() * 0.02; }

        /// <summary>Aralığın BAŞINDAKİ ölü bölümün payı (0..1).</summary>
        public double DeadHead
        {
            get
            {
                int i = 0;
                while (i < Diffs.Length && IsDead(i)) i++;
                return (Values[i] - Values[0]) / (Values[Values.Length - 1] - Values[0]);
            }
        }

        /// <summary>Aralığın SONUNDAKİ ölü bölümün payı (0..1).</summary>
        public double DeadTail
        {
            get
            {
                int i = Diffs.Length;
                while (i > 0 && IsDead(i - 1)) i--;
                return (Values[Values.Length - 1] - Values[i]) / (Values[Values.Length - 1] - Values[0]);
            }
        }

        /// <summary>Baş + son ölü payı (hiç etkisizse 1).</summary>
        public double DeadShare { get { return Inactive ? 1.0 : Math.Min(1.0, DeadHead + DeadTail); } }
    }

    /// <summary>
    /// G80: bir efektin / üreticinin / geçişin sayı parametrelerini en küçükten en büyüğe tarar ve görüntünün nerede değişmediğini bulur.
    /// Kalıcı test (EffectsSandbox) ile check-effect aynı kodu kullanır. Belirlenimlidir: test karesi formülle üretilir, System.Random yok.
    /// Bir örnek yalnız bir iş parçacığından kullanılır (Skia nesneleri sahibine aittir); paralel tarama için her iş parçacığı kendininkini kurar.
    /// </summary>
    public sealed class ParamSweeper : IDisposable
    {
        public const int Steps = 11;
        /// <summary>Bu paydan fazlası ölüyse uyarılır ("aralığın > %35'i ölü").</summary>
        public const double DeadShareLimit = 0.35;

        private static readonly double[] EffectTimes = { 0.07, 0.15, 0.4, 0.9, 2.1 };
        private static readonly double[] TransitionPoints = { 0.25, 0.5, 0.75 };
        private const int HoldMs = 2500;
        private const int Seed = 1234;

        private readonly EffectDescriptor _d;
        private readonly CompiledEffect _effect;
        private readonly int _w, _h;
        private readonly byte[] _input, _output;
        private EffectChain _chain;
        private TransitionRenderer _transition;
        private RenderTarget _from, _to, _dest;

        /// <summary>Taranan parametre dışındakiler için varsayılan yerine verilecek değerler (ör. kontrol eden seçim).</summary>
        public Dictionary<string, double> Fixed { get; } = new Dictionary<string, double>();
        /// <summary>Renk parametreleri için "#RRGGBB" (verilmeyenler varsayılan).</summary>
        public Dictionary<string, string> Colors { get; } = new Dictionary<string, string>();

        public ParamSweeper(EffectDescriptor descriptor, CompiledEffect effect, int width, int height)
        {
            _d = descriptor;
            _effect = effect;
            _w = width;
            _h = height;
            _output = new byte[width * height * 4];
            _input = descriptor.IsGenerator ? new byte[width * height * 4] : TestImage(width, height, false);
            if (descriptor.IsTransition)
            {
                _transition = new TransitionRenderer();
                _from = Target(_input);
                _to = Target(TestImage(width, height, true));
                _dest = Target(new byte[width * height * 4]);
            }
            else _chain = new EffectChain { Fps = 30 };
        }

        /// <summary>Tarama yapılabilecek parametre mi (sayı; seçim ve renk değil; aralığı olan)?</summary>
        public static bool IsSweepable(EffectParam p)
        {
            return p.Type == "float" && p.Choices == null && p.Max > p.Min;
        }

        /// <summary>
        /// Parametreyi Min..Max arasında tarar. Koşullu ("@showIf") parametrede kontrol eden parametre, Fixed'de verilmemişse koşulu sağlayan değere getirilir.
        /// </summary>
        public ParamSweepResult Sweep(EffectParam p)
        {
            var values = new List<double>();
            for (int i = 0; i < Steps; i++)
            {
                double v = p.Min + (p.Max - p.Min) * i / (Steps - 1);
                if (p.IsInt) v = Math.Round(v);
                if (values.Count == 0 || v != values[values.Count - 1]) values.Add(v);   // tamsayıda aynı değeri iki kez deneme
            }

            var fixedValues = new Dictionary<string, double>(Fixed);
            if (p.ShowIf != null && !fixedValues.ContainsKey(p.ShowIf.Param))
            {
                EffectParam ctrl = _d.Params.First(x => x.Name == p.ShowIf.Param);
                fixedValues[ctrl.Name] = p.ShowIf.SatisfyingValue(ctrl);
            }

            var diffs = new double[values.Count - 1];
            byte[] previous = null, current = null;
            for (int i = 0; i < values.Count; i++)
            {
                current = Render(fixedValues, p.Name, values[i], current);
                if (i > 0) diffs[i - 1] = MeanDifference(previous, current);
                byte[] swap = previous;
                previous = current;
                current = swap;
            }
            return new ParamSweepResult { Name = p.Name, Values = values.ToArray(), Diffs = diffs };
        }

        private PresetValues Values(Dictionary<string, double> fixedValues, string name, double value)
        {
            PresetValues pv = PresetValues.FromDefaults(_d);
            pv.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = HoldMs, DecayMs = 0, Curve = "linear" };   // uEnv = 1; uProgress örnek anlarında 0..0,84 arasında gezer
            foreach (var kv in fixedValues) pv.Floats[kv.Key] = (float)kv.Value;
            foreach (var kv in Colors) pv.Colors[kv.Key] = kv.Value;
            pv.Floats[name] = (float)value;
            return pv;
        }

        // Bir değerin bütün örnek anları art arda tek tampona
        private byte[] Render(Dictionary<string, double> fixedValues, string name, double value, byte[] buffer)
        {
            int frame = _w * _h * 4;
            int count = _d.IsTransition ? TransitionPoints.Length : EffectTimes.Length;
            if (buffer == null) buffer = new byte[frame * count];
            PresetValues pv = Values(fixedValues, name, value);
            for (int t = 0; t < count; t++)
            {
                if (_d.IsTransition)
                {
                    double duration = _d.Meta.DurationMs / 1000.0;
                    _transition.Render(new TransitionInstance { Effect = _effect, Descriptor = _d, Values = pv, Seed = Seed },
                        _from, _to, _dest, TransitionPoints[t], TransitionPoints[t] * duration, duration, 30);
                    System.Runtime.InteropServices.Marshal.Copy(_dest.Bitmap.GetPixels(), buffer, t * frame, frame);
                }
                else
                {
                    _chain.Items.Clear();
                    _chain.Items.Add(new EffectInstance
                    {
                        Effect = _effect, Descriptor = _d, Values = pv, StartSeconds = 0, Seed = Seed, Intensity = 1f,
                        BlendOverride = _d.IsGenerator ? "normal" : null
                    });
                    _chain.Render(_input, _output, _w, _h, EffectTimes[t]);
                    Buffer.BlockCopy(_output, 0, buffer, t * frame, frame);
                }
            }
            return buffer;
        }

        private RenderTarget Target(byte[] bgra)
        {
            var t = RenderTarget.CreateCpu(_w, _h);
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, t.Bitmap.GetPixels(), bgra.Length);
            return t;
        }

        private static double MeanDifference(byte[] a, byte[] b)
        {
            long sum = 0;
            for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
            return (double)sum / a.Length;
        }

        /// <summary>Renk parametresi: siyah ile beyaz verildiğinde kareler arasındaki ortalama fark (0 = renk etkisiz).</summary>
        public double ColorDifference(EffectParam p)
        {
            string old;
            bool had = Colors.TryGetValue(p.Name, out old);
            EffectParam number = _d.Params.First(x => x.Type == "float");
            Colors[p.Name] = "#000000";
            byte[] a = Render(Fixed, number.Name, Fixed.ContainsKey(number.Name) ? Fixed[number.Name] : number.Default, null);
            Colors[p.Name] = "#FFFFFF";
            byte[] b = Render(Fixed, number.Name, Fixed.ContainsKey(number.Name) ? Fixed[number.Name] : number.Default, null);
            if (had) Colors[p.Name] = old; else Colors.Remove(p.Name);
            return MeanDifference(a, b);
        }

        /// <summary>
        /// Bir dosyanın bütün sayı parametrelerini tarar ve SORUNLULARI döndürür (hiç etkisiz ya da aralığın %35'inden fazlası ölü).
        /// Önce küçük karede (320×180); şüpheliler büyük karede yeniden ölçülür (piksel birimli ayarlar küçük karede yanlışlıkla ölü görünür).
        /// Süre bütçesi dolarsa kalanlar atlanır ve timedOut true olur.
        /// </summary>
        public static List<ParamSweepResult> FindProblems(EffectDescriptor d, CompiledEffect effect, int recheckWidth, int recheckHeight,
            TimeSpan budget, out bool timedOut)
        {
            timedOut = false;
            var problems = new List<ParamSweepResult>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var suspects = new List<EffectParam>();
            using (var small = new ParamSweeper(d, effect, 320, 180))
                foreach (EffectParam p in d.Params.Where(IsSweepable))
                {
                    if (clock.Elapsed > budget) { timedOut = true; break; }
                    if (IsProblem(small.Sweep(p))) suspects.Add(p);
                }
            if (suspects.Count == 0) return problems;
            using (var large = new ParamSweeper(d, effect, recheckWidth, recheckHeight))
                foreach (EffectParam p in suspects)
                {
                    if (clock.Elapsed > budget) { timedOut = true; break; }
                    ParamSweepResult r = large.Sweep(p);
                    if (IsProblem(r)) problems.Add(r);
                }
            return problems;
        }

        public static bool IsProblem(ParamSweepResult r)
        {
            return r.Inactive || r.DeadShare > DeadShareLimit + 1e-9;
        }

        /// <summary>
        /// Gerçekçi test karesi (BGRA, opak; her çözünürlükte aynı yerleşim): renk geçişli zemin, yeşil perde + yeşil yansımalı nesne,
        /// beyaz parlak leke, küçük ışıklar, ince çizgiler, gri dokulu bölge. second = geçişlerin ikinci karesi (farklı düzen).
        /// </summary>
        public static byte[] TestImage(int w, int h, bool second)
        {
            var b = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                double v = (y + 0.5) / h;
                for (int x = 0; x < w; x++)
                {
                    double u = (x + 0.5) / w;
                    if (second) u = 1.0 - u;
                    double r, g, bl;
                    // zemin: yatayda ton, dikeyde parlaklık
                    Hue(u * 0.85, out r, out g, out bl);
                    double light = 0.08 + 0.85 * v;
                    r *= light; g *= light; bl *= light;
                    if (u < 0.34 && v > 0.30)
                    {   // yeşil perde: aşağı doğru anahtar renginden sapan tonlar
                        double k = (v - 0.30) / 0.70;
                        r = 0.05 * k + 0.10 * u; g = 0.69 - 0.25 * k; bl = 0.25 + 0.20 * u;
                    }
                    double sx = (u - 0.18) * w / h, sy = v - 0.66;
                    if (sx * sx + sy * sy < 0.030) { r = 0.55 + 0.3 * sx; g = 0.66; bl = 0.45; }          // yeşil yansımalı ten benzeri nesne
                    double cx = (u - 0.62) * w / h, cy = v - 0.34;
                    if (cx * cx + cy * cy < 0.022) { r = g = bl = 0.97; }                                // büyük parlak leke
                    if (u > 0.72 && v < 0.30 && Hash(x * 90 / h, y * 90 / h) > 0.90) { r = g = bl = 1.0; }   // küçük ışıklar
                    if (v > 0.74 && u > 0.40 && (int)(u * w / h * 40 + v * 12) % 3 == 0) { r = g = bl = 0.04; }   // ince çizgiler
                    if (u > 0.72 && v > 0.36 && v < 0.70)
                    {   // gri, ince dokulu bölge (keskinleştirme / kenar / gürültü için)
                        double n = 0.45 + 0.16 * (Hash(x * 270 / h, y * 270 / h) - 0.5) + 0.20 * (v - 0.5);
                        r = g = bl = n;
                    }
                    if (u > 0.42 && u < 0.56 && v > 0.45 && v < 0.68) { r = 0.82; g = 0.16; bl = 0.14; }    // düz kırmızı dikdörtgen (sert kenar)
                    int i = (y * w + x) * 4;
                    b[i] = Byte(bl); b[i + 1] = Byte(g); b[i + 2] = Byte(r); b[i + 3] = 255;
                }
            }
            return b;
        }

        private static byte Byte(double v) { return (byte)(Math.Max(0, Math.Min(1, v)) * 255 + 0.5); }

        private static double Hash(int x, int y)
        {
            unchecked
            {
                uint n = (uint)x * 374761393U + (uint)y * 668265263U;
                n = (n ^ (n >> 13)) * 1274126177U;
                return ((n ^ (n >> 16)) & 1023) / 1023.0;
            }
        }

        private static void Hue(double h, out double r, out double g, out double b)
        {
            r = Math.Max(0, Math.Min(1, Math.Abs(h * 6 - 3) - 1));
            g = Math.Max(0, Math.Min(1, 2 - Math.Abs(h * 6 - 2)));
            b = Math.Max(0, Math.Min(1, 2 - Math.Abs(h * 6 - 4)));
        }

        public void Dispose()
        {
            if (_chain != null) { _chain.Dispose(); _chain = null; }
            if (_transition != null) { _transition.Dispose(); _transition = null; }
            if (_from != null) { _from.Dispose(); _to.Dispose(); _dest.Dispose(); _from = null; }
        }
    }
}
