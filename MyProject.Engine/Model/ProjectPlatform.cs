using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G46: proje düzeyinde "platform" (reels, tiktok, shorts, youtube, square, portrait45). Yalnız setPlatform ile verilince belgeye yazılır;
    /// verilmediyse JSON'da alan yoktur (eski projeler bayt bayt aynı). Güvenli alan hesabı için kullanılır (<see cref="PlatformTable"/>).
    /// </summary>
    public sealed partial class ProjectDocument
    {
        /// <summary>Platform adı ya da null (belirtilmemiş).</summary>
        public string Platform { get; set; }
    }

    /// <summary>Platform ön ayarı: tuval en-boy oranı + güvenli alan (arayüzün üstünü örten kısımlar, tuvalin oranı olarak).</summary>
    public sealed class PlatformPreset
    {
        public string Name { get; internal set; }
        public string Title { get { return TitleText.Text; } }
        /// <summary>Ad, çeviri anahtarlı (G87).</summary>
        public MessageText TitleText { get; internal set; }
        /// <summary>setCanvas'ın "aspect" değeri ("9:16"…).</summary>
        public string Aspect { get; internal set; }
        public int Width { get; internal set; }
        public int Height { get; internal set; }
        /// <summary>Örtülen kenar payları, tuval boyutuna oran (0–1).</summary>
        public double InsetTop { get; internal set; }
        public double InsetBottom { get; internal set; }
        public double InsetLeft { get; internal set; }
        public double InsetRight { get; internal set; }
        public string Source { get; internal set; }

        /// <summary>Güvenli dikdörtgen (x, y, w, h; hepsi 0–1).</summary>
        public double[] SafeRect
        {
            get { return new[] { InsetLeft, InsetTop, 1 - InsetLeft - InsetRight, 1 - InsetTop - InsetBottom }; }
        }
    }

    /// <summary>
    /// Platform tablosu (C42/C52). DEĞERLERİN KAYNAĞI: kısa dikey video platformlarının (Instagram Reels, TikTok, YouTube Shorts) yayımlanmış
    /// yaratıcı kılavuzlarındaki "güvenli bölge" önerilerinin ortak, tutucu özeti: arayüz (kullanıcı adı + açıklama + düğmeler) altta ~%20'yi,
    /// sağdaki beğen/yorum sütunu ~%12'yi, üstteki arama/sekme şeridi ~%8'i örter. Platformlar bu sayıları arada değiştirir; bunlar
    /// "metni/yüzü bunun içinde tut" için bilerek tutucu seçilmiş ortak değerlerdir, resmî bir ölçü değildir.
    /// YouTube (yatay): TV/eski ekranlarda kenar kırpması için başlık-güvenli (title-safe) alan geleneği: her kenardan %5.
    /// Kare ve 4:5 gönderi: arayüz videonun üstünü örtmez; güvenli alan = tüm tuval (0 pay).
    /// </summary>
    public static class PlatformTable
    {
        private const string ShortSource = "Reels/TikTok/Shorts yaratıcı kılavuzlarının ortak tutucu özeti: alt %20, sağ %12, üst %8 arayüzle örtülür.";

        private static readonly List<PlatformPreset> Items = new List<PlatformPreset>
        {
            new PlatformPreset { Name = "reels", TitleText = "Instagram Reels", Aspect = "9:16", Width = 1080, Height = 1920, InsetTop = 0.08, InsetBottom = 0.20, InsetRight = 0.12, Source = ShortSource },
            new PlatformPreset { Name = "tiktok", TitleText = "TikTok", Aspect = "9:16", Width = 1080, Height = 1920, InsetTop = 0.08, InsetBottom = 0.20, InsetRight = 0.12, Source = ShortSource },
            new PlatformPreset { Name = "shorts", TitleText = "YouTube Shorts", Aspect = "9:16", Width = 1080, Height = 1920, InsetTop = 0.08, InsetBottom = 0.20, InsetRight = 0.12, Source = ShortSource },
            new PlatformPreset { Name = "youtube", TitleText = "YouTube", Aspect = "16:9", Width = 1920, Height = 1080, InsetTop = 0.05, InsetBottom = 0.05, InsetLeft = 0.05, InsetRight = 0.05, Source = "Başlık-güvenli alan geleneği: her kenardan %5." },
            new PlatformPreset { Name = "square", TitleText = Msg.T("engine.platform.square", "Kare (1:1)"), Aspect = "1:1", Width = 1080, Height = 1080, Source = "Arayüz videonun üstünü örtmez: güvenli alan tüm tuval." },
            new PlatformPreset { Name = "portrait45", TitleText = Msg.T("engine.platform.portrait45", "Dikey gönderi (4:5)"), Aspect = "4:5", Width = 1080, Height = 1350, Source = "Arayüz videonun üstünü örtmez: güvenli alan tüm tuval." }
        };

        public static IReadOnlyList<PlatformPreset> All { get { return Items; } }
        public static IEnumerable<string> Names { get { return Items.Select(i => i.Name); } }

        public static PlatformPreset Find(string name)
        {
            return name == null ? null : Items.FirstOrDefault(i => i.Name == name);
        }
    }
}
