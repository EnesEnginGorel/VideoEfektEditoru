using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G59: üretici klibin (formülle çizilen katman) zaman çizgisindeki görünümü: ayrı renk, "✦ ad" etiketi ve formülden üretilen küçük kareler.
    // Küçük kareler arka planda (ThumbnailRenderer'ın kendi iş parçacığında) çizilir; boyama hiçbir zaman beklemez.
    public partial class TimelineView
    {
        private const string GeneratorMark = "✦ ";
        private GeneratorStrips _generatorStrips;

        private static Color GeneratorBarColor { get { return UiTheme.Blend(UiTheme.CategoryColor("Stil"), UiTheme.TimelineVideoBar, 0.35); } }

        /// <summary>Üretici klibin zaman çizgisindeki adı ("Gradyan"); klip üretici değilse null.</summary>
        public string GeneratorClipLabel(string clipId)
        {
            ClipItem c = _session == null ? null : _session.Document.FindClip(clipId);
            return c == null || c.Generator == null ? null : GeneratorName(c);
        }

        /// <summary>Test/tanı: üretici klibin küçük karesi hazır mı.</summary>
        public bool GeneratorThumbnailReady(string clipId)
        {
            return _generatorStrips != null && _generatorStrips.Ready(clipId);
        }

        private string GeneratorName(ClipItem clip)
        {
            EffectDescriptor d = GeneratorLibrary.Resolve(_effects, clip.Generator.Effect);
            return d != null ? EffectText.Name(d) : clip.Generator.Effect;
        }

        // ---------------------------------------------------------------- çizim

        /// <summary>Çubuk: zemin rengi + döşenmiş küçük kare (tuval oranında) + solda "✦ ad" hapı.</summary>
        private void DrawGeneratorClip(Graphics g, ItemInfo it, Rectangle bar, int cw)
        {
            ClipItem clip = it.Clip;
            Color fill = GeneratorBarColor;
            FillBar(g, bar, fill);
            int visLeft = Math.Max(bar.Left, ContentLeft), visRight = Math.Min(bar.Right, cw);
            if (visRight <= visLeft) return;

            CanvasData canvas = _session.Document.Canvas;
            int th = Math.Max(8, bar.Height);
            int tw = Math.Max(8, Math.Min(th * 4, (int)Math.Round((double)th * canvas.Width / Math.Max(1, canvas.Height))));
            if (_generatorStrips == null) _generatorStrips = new GeneratorStrips(this, _effects);
            Bitmap thumb = _generatorStrips.Get(clip, tw, th);
            if (thumb != null)
            {
                GraphicsState saved = g.Save();
                g.SetClip(Rectangle.Intersect(bar, new Rectangle(ContentLeft, bar.Top, cw - ContentLeft, bar.Height)), CombineMode.Intersect);
                int first = bar.Left < ContentLeft ? (ContentLeft - bar.Left) / thumb.Width : 0;
                for (int k = first; bar.Left + k * thumb.Width < visRight; k++)
                    g.DrawImage(thumb, bar.Left + k * thumb.Width, bar.Top, thumb.Width, thumb.Height);
                g.Restore(saved);
            }

            string name = GeneratorMark + GeneratorName(clip);
            Size ts = TextRenderer.MeasureText(name, UiTheme.CaptionFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            int pillW = Math.Min(ts.Width + UiTheme.Gap, Math.Max(0, visRight - visLeft - UiTheme.SmallGap * 2));
            if (pillW <= UiTheme.Gap) return;
            var pill = new Rectangle(visLeft + UiTheme.SmallGap, bar.Top + UiTheme.SmallGap, pillW, ts.Height);
            FillBar(g, pill, fill);
            TextRenderer.DrawText(g, name, UiTheme.CaptionFont, pill, UiTheme.TimelineBarText, LeftText | TextFormatFlags.HorizontalCenter);
        }

        /// <summary>Çubuğun ipucu (fare üstündeyken).</summary>
        private string GeneratorTipText(ClipItem clip, string span)
        {
            return UiText.F("timeline.generatorTip", clip.Id, GeneratorName(clip), span);
        }

        /// <summary>
        /// Üretici küçük kareleri: klip başına bir resim. Anahtar = üretici + tohum + parametreler + boyut; değişince yeniden istenir
        /// (aynı anda klip başına en çok bir istek: kaydırıcı sürüklenirken kuyruk büyümez). Resim üreticinin 1. saniyesidir.
        /// </summary>
        private sealed class GeneratorStrips
        {
            private const int Oversample = 3;   // ince desenler küçük resimde kaybolmasın: büyük çiz, küçült

            private sealed class Entry
            {
                public string Have, Asked;
                public bool Pending;
                public Bitmap Picture;
                public int Width, Height;
            }

            private readonly TimelineView _owner;
            private readonly IEffectSource _effects;
            private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
            private ThumbnailRenderer _renderer;
            private bool _disposed;

            public GeneratorStrips(TimelineView owner, IEffectSource effects)
            {
                _owner = owner;
                _effects = effects;
                owner.Disposed += (s, e) => Dispose();
            }

            public bool Ready(string clipId)
            {
                Entry e;
                return _entries.TryGetValue(clipId, out e) && e.Picture != null && !e.Pending && e.Have == e.Asked;
            }

            public Bitmap Get(ClipItem clip, int width, int height)
            {
                if (_disposed || !_owner.IsHandleCreated) return null;
                Entry entry;
                if (!_entries.TryGetValue(clip.Id, out entry)) _entries[clip.Id] = entry = new Entry();
                EffectItem item = clip.Generator;
                string signature = item.Effect + "|" + item.Seed.ToString(CultureInfo.InvariantCulture) + "|" + item.Params.ToString(Newtonsoft.Json.Formatting.None)
                    + "|" + width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture);
                if (!entry.Pending && entry.Have != signature)
                {
                    if (_renderer == null)
                    {
                        _renderer = new ThumbnailRenderer(_effects);
                        _renderer.Ready += OnReady;
                    }
                    entry.Pending = true;
                    entry.Asked = signature;
                    entry.Width = width;
                    entry.Height = height;
                    _renderer.Request(new ThumbnailRequest
                    {
                        Key = clip.Id, EffectRef = item.Effect, Seed = item.Seed, AtMs = 1000,
                        Values = new JObject { ["params"] = item.Params.DeepClone() },
                        Width = width * Oversample, Height = height * Oversample
                    });
                }
                return entry.Picture;
            }

            // RENDER iş parçacığında: sonuç UI iş parçacığına taşınır
            private void OnReady(object sender, ThumbnailResult result)
            {
                try { _owner.BeginInvoke(new Action(() => Apply(result))); }
                catch (InvalidOperationException) { }   // denetim kapandı
            }

            private void Apply(ThumbnailResult result)
            {
                Entry entry;
                if (_disposed || !_entries.TryGetValue(result.Key, out entry)) return;
                entry.Pending = false;
                entry.Have = entry.Asked;   // hatalıysa da: aynı isteği sonsuza dek yineleme
                if (result.Error == null && result.Frames.Count > 0)
                {
                    if (entry.Picture != null) entry.Picture.Dispose();
                    entry.Picture = ClipStripCache.ToBitmap(result.Frames[0], result.Width, result.Height, entry.Height);
                }
                _owner.Invalidate();
            }

            private void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (_renderer != null) { _renderer.Ready -= OnReady; _renderer.Dispose(); _renderer = null; }
                foreach (Entry e in _entries.Values) if (e.Picture != null) e.Picture.Dispose();
                _entries.Clear();
            }
        }
    }
}
