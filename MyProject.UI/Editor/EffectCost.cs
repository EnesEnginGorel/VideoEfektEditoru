using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Controls;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Efekt maliyet rozetinin verisi (G64): her efektin 1080p'de kare başına tahmini süresi (ms), BU bilgisayarda ölçülmüş.
    /// Ölçümü <see cref="EffectTrial"/> yapar (64×64 ve 128×128 deneme karesinden 1080p'ye çevirir); burada yalnız sıraya koyma,
    /// önbellek ve "bitti" haberi var. İlk gösterimde bir kez ölçülür, oturum boyunca önbellekte kalır; ölçüm ARKA PLANDA koşar (arayüz kilitlenmez),
    /// sonuç gelince <see cref="Measured"/> UI iş parçacığında tetiklenir ve rozet yeniden çizilir.
    /// Ölçümler tek tek yapılır (aynı anda iki Skia ölçümü birbirini yavaşlatıp rakamı bozardı).
    /// </summary>
    internal static class EffectCost
    {
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, double> Cache = new Dictionary<string, double>(StringComparer.Ordinal);
        private static readonly HashSet<string> Pending = new HashSet<string>(StringComparer.Ordinal);
        private static readonly SemaphoreSlim OneAtATime = new SemaphoreSlim(1, 1);

        /// <summary>Bir efektin ölçümü bitti (UI iş parçacığında; efekt kodu).</summary>
        public static event Action<string> Measured;

        /// <summary>Ölçüm kimliği: kod + dosya içeriği (kullanıcı efekti değişirse yeniden ölçülür).</summary>
        private static string Key(string code, EffectDescriptor d)
        {
            return code + "|" + (d.Sksl == null ? 0 : d.Sksl.GetHashCode()).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Ölçülmüşse ms (1080p, kare başına); yoksa false. Hesap yapmaz, UI iş parçacığını bekletmez.</summary>
        public static bool TryGet(IEffectSource effects, string code, out double ms)
        {
            ms = 0;
            EffectDescriptor d = effects == null || code == null ? null : effects.Resolve(code);
            if (d == null) return false;
            lock (Gate) return Cache.TryGetValue(Key(code, d), out ms);
        }

        /// <summary>Ölçülmediyse arka planda ölçmeye başlar (zaten ölçülüyorsa ya da ölçülmüşse bir şey yapmaz). Hemen döner.</summary>
        public static void Request(IEffectSource effects, string code)
        {
            EffectDescriptor d = effects == null || code == null ? null : effects.Resolve(code);
            if (d == null || d.Sksl == null) return;
            string key = Key(code, d);
            lock (Gate)
            {
                if (Cache.ContainsKey(key) || !Pending.Add(key)) return;
            }
            SynchronizationContext ui = SynchronizationContext.Current;
            string sksl = d.Sksl;
            Task.Run(() =>
            {
                double ms = -1;
                OneAtATime.Wait();
                try
                {
                    EffectTrialResult r = EffectTrial.Check(sksl);
                    if (r.Ok) ms = r.Estimated1080pMs;
                }
                catch (Exception) { ms = -1; }
                finally { OneAtATime.Release(); }
                lock (Gate)
                {
                    Pending.Remove(key);
                    if (ms >= 0) Cache[key] = ms;
                }
                if (ms < 0) return;
                SendOrOnThread(ui, () => { Action<string> h = Measured; if (h != null) h(code); });
            });
        }

        private static void SendOrOnThread(SynchronizationContext ui, Action a)
        {
            if (ui != null) ui.Post(_ => a(), null);
            else a();
        }

        /// <summary>Önbelleği siler (yalnız test: yeniden ölçüm için).</summary>
        public static void ClearCache()
        {
            lock (Gate) { Cache.Clear(); }
        }

        /// <summary>Ölçüm şu an sürüyor mu (test).</summary>
        public static bool AnyPending { get { lock (Gate) return Pending.Count > 0; } }
    }

    /// <summary>Rozetin metni, rengi ve çizimi (liste ve denetçi aynı görünümü kullanır).</summary>
    internal static class CostBadge
    {
        /// <summary>
        /// Rozet yalnız efekt gerçekten ağırsa çizilir (G98 Aşama 2): kare başına 100 ms'yi aşan efekt önizlemeyi takıltır. Ötekilerde ms sayısı kullanıcıya
        /// bir şey söylemiyordu.
        /// </summary>
        public static bool IsHeavy(double ms) { return ms >= UiTheme.CostMediumMs; }

        /// <summary>Rozetin araç ipucu: ölçülen süre ve ne yapılacağı.</summary>
        public static string Tooltip(double ms) { return UiText.F("fx.heavyTip", ms.ToString("0", UiText.Culture)); }

        public static string Text { get { return UiText.T("fx.heavy"); } }

        /// <summary>&lt; 30 ms yeşil, &lt; 100 ms sarı, aksi halde kırmızı (UiTheme belirteçleri).</summary>
        public static Color ColorOf(double ms)
        {
            if (ms < UiTheme.CostFastMs) return UiTheme.CostFast;
            if (ms < UiTheme.CostMediumMs) return UiTheme.CostMedium;
            return UiTheme.CostSlow;
        }

        public static Size Measure()
        {
            Size t = TextRenderer.MeasureText(Text, UiTheme.CaptionFont, Size.Empty, Flags);
            return new Size(t.Width + 2 * UiTheme.Space2, t.Height + UiTheme.Space1);
        }

        private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        /// <summary>Rozeti, verilen alanın sağına dayalı ve dikey ortalı çizer; çizilen dikdörtgeni döner. Efekt ağır değilse çizmez (boş).</summary>
        public static Rectangle DrawRight(Graphics g, Rectangle area, double ms, bool onAccent = false)
        {
            if (!IsHeavy(ms)) return Rectangle.Empty;
            Size size = Measure();
            var r = new Rectangle(area.Right - size.Width, area.Top + (area.Height - size.Height) / 2, size.Width, size.Height);
            Color c = ColorOf(ms);
            RoundRect.Smooth(g);
            // Vurgu renginde seçili satırda şeffaf pil okunmaz: düz yüzey rengi pil + renkli yazı
            RoundRect.Fill(g, r, r.Height / 2f, onAccent ? UiTheme.Surface : UiTheme.WithOpacity(c, 0.18));
            TextRenderer.DrawText(g, Text, UiTheme.CaptionFont, r, c, Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return r;
        }
    }
}
