using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.Video;

namespace MyProject.UI.Editor
{
    // Çizim. Kural: OnPaint hiçbir şeyi yüklemez/çevirmez; yalnız hazır Bitmap'leri ve belgeyi çizer (60 öğede ≤ 16 ms hedefi).
    public partial class TimelineView
    {
        /// <summary>Seçili olmayan öğedeki elmasın saydamlığı (0–255): görünür ama baskın değil.</summary>
        internal const int FaintDiamondAlpha = 140;
        private const TextFormatFlags LeftText = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        /// <summary>"0:03.0" biçimi (dakika:saniye.onda).</summary>
        public static string FormatTime(long ms)
        {
            if (ms < 0) ms = 0;
            return (ms / 60000).ToString(CultureInfo.InvariantCulture) + ":" + ((ms % 60000) / 1000).ToString("00", CultureInfo.InvariantCulture)
                + "." + ((ms % 1000) / 100).ToString(CultureInfo.InvariantCulture);
        }

        private long TickStepMs()
        {
            foreach (long s in TickStepsMs)
                if (s * _pps / 1000.0 >= MinTickPixels) return s;
            return TickStepsMs[TickStepsMs.Length - 1];
        }

        // Renkler: mevcut belirteçlerden türetilir (iki temada da çalışır)
        private static Color AudioBarColor { get { return UiTheme.Blend(UiTheme.Success, UiTheme.TimelineVideoBar, 0.55); } }
        private static Color ImageBarColor { get { return UiTheme.Blend(UiTheme.Warning, UiTheme.TimelineVideoBar, 0.55); } }
        private static Color TextBarColor { get { return UiTheme.TextItemColor; } }
        private static Color WaveColor { get { return UiTheme.Blend(UiTheme.Accent, UiTheme.TimelineRuler, 0.2); } }
        private static Color FreezeBarColor { get { return UiTheme.Blend(UiTheme.Accent, UiTheme.TimelineVideoBar, 0.75); } }   // G68: donmuş parça

        /// <summary>G68: donmuş parçanın ve ters klibin izdeki simgeleri.</summary>
        public const string ReverseMark = "⟲";
        public static string FrozenMark { get { return UiText.T("timeline.frozenMark"); } }

        /// <summary>G68: klip çubuğunda yazacak ad: donmuş parçada "❄ Donmuş", ters klipte "⟲ ad".</summary>
        internal static string ClipCaption(ClipItem clip, string file)
        {
            if (clip.FreezeAtMs.HasValue) return FrozenMark;
            return clip.Reverse ? ReverseMark + " " + file : file;
        }

        /// <summary>Test için: öğenin çubuğunda yazan klip adı (klip değilse null).</summary>
        public string CaptionOf(string id)
        {
            ItemInfo it = FindInfo(id);
            if (it == null || it.Clip == null) return null;
            MediaRef media = _session.Document.FindMedia(it.Clip.Media);
            return ClipCaption(it.Clip, media == null || string.IsNullOrEmpty(media.Path) ? "video" : Path.GetFileName(media.SourcePath ?? media.Path));
        }

        private static Color GroupColor(int index)
        {
            Color[] palette = { UiTheme.Warning, UiTheme.Success, UiTheme.Accent, UiTheme.Danger, UiTheme.TimelineMarker };
            return palette[index % palette.Length];
        }

        private readonly List<Rectangle> _nameRects = new List<Rectangle>();   // bu çizimde yazılan klip / yazı / efekt adları

        /// <summary>Adın kapladığı yeri not eder: oynatma çizgisi orada kesilir, ad çizginin altında kalmaz.</summary>
        private void NoteName(string text, Font font, Rectangle area)
        {
            int w = Math.Min(area.Width, FitText.Width(text, font) + UiTheme.Space1), h = Math.Min(area.Height, font.Height);
            if (w > 0) _nameRects.Add(new Rectangle(area.X, area.Y + (area.Height - h) / 2, w, h));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(UiTheme.TimelineBackground);
            if (_session == null) return;
            EnsureLayout();

            int cw = CanvasWidth;
            int left = ContentLeft;
            long step = TickStepMs();
            long firstTick = (_scrollMs / step) * step;
            Rectangle area = new Rectangle(left, HeaderHeight, Math.Max(0, cw - left), ViewHeight);

            _nameRects.Clear();
            Rectangle dirty = e.ClipRectangle;   // yalnız yeniden çizilmesi istenen bölge: dışındaki satırlar atlanır
            g.SetClip(area);
            foreach (RowInfo row in _rows)
            {
                int top = AbsY(row.Top);
                if (top + row.Height < HeaderHeight || top > CanvasHeight || top + row.Height < dirty.Top || top > dirty.Bottom) continue;
                DrawRowBackground(g, row, left, cw);
            }
            using (var gridPen = new Pen(UiTheme.TimelineGrid))
                for (long t = firstTick; XAtMs(t) < cw; t += step)
                {
                    int x = XAtMs(t);
                    if (x >= left) g.DrawLine(gridPen, x, HeaderHeight, x, CanvasHeight);
                }
            using (var markerPen = new Pen(UiTheme.TimelineMarker))
                foreach (Marker m in _session.Document.Markers)
                {
                    int x = XAtMs(m.AtMs);
                    g.DrawLine(markerPen, x, HeaderHeight, x, CanvasHeight);
                }
            DrawBeatLines(g, cw, false);   // G46: ölçü başı / vurgulu vuruşların soluk çizgileri (analiz yoksa hiçbir şey)

            foreach (RowInfo row in _rows)
            {
                int top = AbsY(row.Top);
                if (top + row.Height < HeaderHeight || top > CanvasHeight || top + row.Height < dirty.Top || top > dirty.Bottom) continue;
                DrawRowItems(g, row, cw);
            }

            DrawBeatPlaces(g, cw, false);
            DrawTransitions(g, cw);   // G53: geçiş bandı + "⇄ ad" rozeti
            DrawGhosts(g, cw);
            DrawKeyframeHint(g, cw);
            g.ResetClip();

            DrawBlankRows(g);
            DrawHeaderColumn(g);
            DrawHeader(g, cw, firstTick, step);
            DrawHeaderFocus(g);
            DrawPlayhead(g, cw, CanvasHeight);
            DrawDropLine(g, cw);   // G96: en üstte, başlık sütununun da üstünde
        }

        // ---------------------------------------------------------------- Satır zeminleri

        private void DrawRowBackground(Graphics g, RowInfo row, int left, int cw)
        {
            int top = AbsY(row.Top);
            if (row.IsCamera)
            {
                using (var b = new SolidBrush(UiTheme.TimelineRuler)) g.FillRectangle(b, left, top, cw - left, row.Height);
                return;
            }
            if (row.Track.Kind == ProjectDocument.EffectsKind)
            {
                for (int i = 0; i < row.LaneCount; i++)
                    using (var b = new SolidBrush((row.Index + i) % 2 == 0 ? UiTheme.TimelineLane : UiTheme.TimelineLaneAlt))
                        g.FillRectangle(b, left, top + i * LaneHeight, cw - left, LaneHeight);
                using (var pen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(pen, left, top + row.Height - 1, cw, top + row.Height - 1);
                return;
            }
            if (row.StartsAudioSection)
            {
                // görüntü izleri ile ses izleri arasındaki ayırıcı bant
                using (var b = new SolidBrush(UiTheme.TimelineRuler)) g.FillRectangle(b, left, top - SectionGapHeight, cw - left, SectionGapHeight);
                using (var pen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(pen, left, top - 1, cw, top - 1);
            }
            using (var b = new SolidBrush(row.Index % 2 == 0 ? UiTheme.TimelineLane : UiTheme.TimelineLaneAlt))
                g.FillRectangle(b, left, top, cw - left, row.Height);
            using (var pen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(pen, left, top + row.Height - 1, cw, top + row.Height - 1);
        }

        private void DrawRowItems(Graphics g, RowInfo row, int cw)
        {
            ProjectDocument doc = _session.Document;
            if (row.IsCamera)
            {
                foreach (DiamondInfo d in TimelineItems.Diamonds(doc.Camera))
                    DrawDiamond(g, CameraDiamondCenter(row, d.TMs), IsDiamondSelected(CameraData.Id, d.TMs), false);
                return;
            }
            Track t = row.Track;
            bool dim = IsDimmed(t);
            try { DrawRowItemsCore(g, row, cw, t, dim, doc); DrawInvite(g, row); }
            finally
            {
                // G43-c: kilitli iz çizgili soluk desenle, gizli iz soluk örtüyle belli olur
                Rectangle rr = new Rectangle(ContentLeft, AbsY(row.Top), Math.Max(0, cw - ContentLeft), row.Height);
                if (t.Hidden) DrawDimOverlay(g, rr);
                if (t.Locked)
                    using (var hb = new System.Drawing.Drawing2D.HatchBrush(System.Drawing.Drawing2D.HatchStyle.WideUpwardDiagonal, Color.FromArgb(70, UiTheme.TimelineRulerText), Color.Transparent))
                        g.FillRectangle(hb, rr);
            }
        }

        private void DrawRowItemsCore(Graphics g, RowInfo row, int cw, Track t, bool dim, ProjectDocument doc)
        {
            switch (t.Kind)
            {
                case ProjectDocument.EffectsKind:
                    for (int i = 0; i < t.Items.Count; i++)
                    {
                        ItemInfo it = EffectInfo(t, i);
                        Rectangle r = BarRect(it);
                        if (r.Right < ContentLeft || r.Left > cw || r.Bottom < HeaderHeight || r.Top > CanvasHeight) continue;
                        DrawEffectBar(g, it, r, cw);
                    }
                    break;

                case ProjectDocument.VideoKind:
                case ProjectDocument.AudioKind:
                    foreach (ClipItem c in t.Clips)
                    {
                        ItemInfo it = ItemInfo.ForClip(doc, t, c);
                        Rectangle r = BarRect(it);
                        if (r.Right < ContentLeft || r.Left > cw) continue;
                        if (it.Kind == ItemKind.AudioClip) DrawAudioClip(g, it, r, cw);
                        else DrawVisualClip(g, it, r, row, cw);
                        if (dim) DrawDimOverlay(g, HitRect(it, row));
                        DrawItemDecor(g, it, r, cw);
                    }
                    break;

                case ProjectDocument.TextKind:
                    foreach (TextItem x in t.Texts)
                    {
                        ItemInfo it = ItemInfo.ForText(t, x);
                        Rectangle r = BarRect(it);
                        if (r.Right < ContentLeft || r.Left > cw) continue;
                        FillBar(g, r, TextBarColor);
                        Rectangle tr = new Rectangle(Math.Max(r.Left, ContentLeft) + UiTheme.SmallGap, r.Top, Math.Max(0, Math.Min(r.Right, cw) - Math.Max(r.Left, ContentLeft) - UiTheme.SmallGap), r.Height);
                        TextRenderer.DrawText(g, Clip30(x.Text), UiTheme.BodyFont, tr, UiTheme.TimelineBarText, LeftText);
                        NoteName(Clip30(x.Text), UiTheme.BodyFont, tr);
                        DrawItemDecor(g, it, r, cw);
                    }
                    break;
            }
        }

        private bool IsDimmed(Track t)
        {
            if (!t.HasAudioSettings) return false;
            if (t.Muted) return true;
            return !t.Solo && _session.Document.Tracks.Any(x => x.Solo);
        }

        private void DrawDimOverlay(Graphics g, Rectangle r)
        {
            using (var b = new SolidBrush(Color.FromArgb(150, UiTheme.TimelineBackground))) g.FillRectangle(b, r);
        }

        private static void FillBar(Graphics g, Rectangle r, Color fill)
        {
            SmoothingMode old = g.SmoothingMode;
            RoundRect.Smooth(g);
            RoundRect.Fill(g, r, UiTheme.RadiusSmall, fill);
            g.SmoothingMode = old;
        }

        // ---------------------------------------------------------------- Efekt çubuğu (eski çizim)

        private void DrawEffectBar(Graphics g, ItemInfo it, Rectangle r, int canvasWidth)
        {
            EffectItem item = it.Effect;
            EffectDescriptor d = _effects != null ? _effects.Resolve(item.Effect) : null;
            Color fill = UiTheme.CategoryColor(d != null ? d.Meta.Category : null);
            string name = d != null ? EffectText.Name(d) : item.Effect;
            if (!string.IsNullOrEmpty(item.Label)) name += " · " + item.Label;

            // Yuvarlak köşeli çubuk (RadiusSmall); köşe yarıçapı çubuk alçaksa yüksekliğin yarısıyla sınırlanır
            FillBar(g, r, fill);

            // zarf eğrisi: öğrenci uEnv'in şeklini görsün (0..1 → çubuk yüksekliğinin %70'i)
            if (item.Envelope != null && item.Envelope.TotalMs > 0)
            {
                EnvelopeSpec spec = item.Envelope.ToSpec();
                double curveH = r.Height * 0.7;
                int x0 = Math.Max(r.Left, ContentLeft);
                int x1 = Math.Min(r.Right, canvasWidth);
                var pts = new List<PointF>();
                for (int x = x0; x <= x1; x += 2)
                {
                    double tMs = (x - r.Left) * 1000.0 / _pps;
                    float y = (float)(r.Bottom - 2 - Math.Max(0.0, Math.Min(EnvelopeSpec.MaxValue, spec.Evaluate(Math.Min(tMs, spec.TotalMs - 0.001)))) * curveH);   // [0, 1,25] dışına çıkmaz
                    pts.Add(new PointF(x, y));
                }
                if (pts.Count >= 2)
                {
                    // Çizgi çubuğun YUVARLAK gövdesine kırpılır (köşeden dışarı taşmasın); kırpma yolu 1 px içeride:
                    // kırpmanın kenarı yumuşatılmaz, dolgunun yumuşak kenar pikselleri çizgiyle boyanmasın.
                    GraphicsState saved = g.Save();
                    using (GraphicsPath body = RoundRect.Path(RoundRect.Inset(r, 1f), Math.Max(0f, UiTheme.RadiusSmall - 1f)))
                    {
                        g.SetClip(body, CombineMode.Intersect);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var pen = new Pen(Color.FromArgb(FaintDiamondAlpha, UiTheme.TimelineBarText))) g.DrawLines(pen, pts.ToArray());   // soluk: üstündeki ad okunsun
                    }
                    g.Restore(saved);
                }
            }

            Rectangle textRect = new Rectangle(Math.Max(r.Left, ContentLeft) + UiTheme.SmallGap, r.Top, Math.Max(0, Math.Min(r.Right, canvasWidth) - Math.Max(r.Left, ContentLeft) - UiTheme.SmallGap), r.Height);
            TextRenderer.DrawText(g, name, UiTheme.BodyFont, textRect, UiTheme.TimelineBarText, LeftText);
            NoteName(name, UiTheme.BodyFont, textRect);
            DrawItemDecor(g, it, r, canvasWidth);
        }

        // ---------------------------------------------------------------- Ortak süsler: kombo çizgisi, rozet, seçim, tutamak, elmas

        private void DrawItemDecor(Graphics g, ItemInfo it, Rectangle r, int cw)
        {
            ProjectDocument doc = _session.Document;
            float corner = Math.Min(UiTheme.RadiusSmall, r.Height / 2f);

            // kombo üyeleri: aynı renkli ince alt çizgi; paketten gelen ama grupsuz efekt eski sarı çizgiyi korur
            int gi = doc.Groups.FindIndex(x => x.Items.Contains(it.Id));
            if (gi >= 0)
                using (var pen = new Pen(GroupColor(gi), 2f)) g.DrawLine(pen, r.Left + corner, r.Bottom - 2, r.Right - corner, r.Bottom - 2);
            else if (it.Effect != null && it.Effect.SourcePackId.HasValue)
                using (var pen = new Pen(UiTheme.TimelinePackLine, 2f)) g.DrawLine(pen, r.Left + corner, r.Bottom - 2, r.Right - corner, r.Bottom - 2);

            DrawSpeedCurve(g, it, r, cw);   // G68: hızı anahtarlı klipte ince eğri

            int badgeRight = Math.Min(r.Right, CanvasWidth) - UiTheme.SmallGap;
            // klibin kendi efektleri: "fx 2"
            if (it.Clip != null && it.Clip.Effects != null && it.Clip.Effects.Count > 0)
                badgeRight = DrawCornerBadge(g, r, badgeRight, "fx " + it.Clip.Effects.Count.ToString(CultureInfo.InvariantCulture));

            // hız rozeti: "2×"; hız anahtarlıysa "~×"
            if (it.Clip != null && !it.Clip.IsImage)
            {
                bool keyed = it.Clip.Animations.ContainsKey("speed");
                if (keyed || Math.Abs(it.Clip.Speed - 1.0) > 1e-9)
                {
                    string txt = keyed ? "~×" : it.Clip.Speed.ToString("0.##", CultureInfo.InvariantCulture) + "×";
                    DrawCornerBadge(g, r, badgeRight, txt);
                }
            }

            bool selected = IsSelected(it.Id);
            if (it.IsClip && !selected && ReachedClipIds.Contains(it.Id))
            {
                // G96: seçili efektin etkilediği klip. Koyu küçük resimde de açık temada da seçilsin diye içeride ince koyu bir ikinci çizgi var.
                SmoothingMode old = g.SmoothingMode;
                RoundRect.Smooth(g);
                RoundRect.Stroke(g, Rectangle.Inflate(r, -2, -2), UiTheme.RadiusSmall, Color.FromArgb(120, UiTheme.PreviewBackground), 1f);
                RoundRect.Stroke(g, r, UiTheme.RadiusSmall, UiTheme.TimelineReach, UiTheme.SelectedCardBorderWidth);
                g.SmoothingMode = old;
            }
            if (selected)
            {
                SmoothingMode old = g.SmoothingMode;
                RoundRect.Smooth(g);
                RoundRect.Stroke(g, r, UiTheme.RadiusSmall, UiTheme.Accent, UiTheme.SelectedCardBorderWidth);   // seçili: 2 px vurgu kenarlığı
                g.SmoothingMode = old;
            }
            else if (it.Id == _hoverId)
            {
                SmoothingMode old = g.SmoothingMode;
                RoundRect.Smooth(g);
                RoundRect.Stroke(g, r, UiTheme.RadiusSmall, UiTheme.Blend(UiTheme.TimelineBarText, UiTheme.TimelineBackground, 0.25), 1f);   // üstündeki: 1 px açık kenarlık
                g.SmoothingMode = old;
            }

            // kenar tutamakları (C23): seçili ya da üzerine gelinen çubuğun İKİ yanında
            if (selected || it.Id == _hoverId)
            {
                int zone = Math.Max(2, Math.Min(HandleWidth, r.Width / 3));
                using (var b = new SolidBrush(UiTheme.Accent))
                {
                    int hh = Math.Max(4, r.Height - UiTheme.SmallGap * 2);
                    int hy = r.Top + (r.Height - hh) / 2;
                    g.FillRectangle(b, r.Left, hy, zone, hh);
                    g.FillRectangle(b, r.Right - zone, hy, zone, hh);
                }
            }

            // keyframe elmasları: anahtarı olan HER öğede görünür (G43-b: "keyframe nerede?"). Seçili değilse soluk ve yalnız gösterir;
            // seçiliyken tam renk ve tıklanıp sürüklenir (düzenleme yalnız seçili öğede).
            if (it.Anim != null && it.Anim.Animations.Count > 0)
                foreach (DiamondInfo d in TimelineItems.Diamonds(it.Anim))
                    DrawDiamond(g, DiamondCenter(it, d.TMs), selected && IsDiamondSelected(it.Id, d.TMs), true, !selected);
        }

        /// <summary>Çubuğun sağ üstünde küçük koyu rozet; sığmıyorsa çizilmez. Sonraki rozetin sağ sınırını döndürür.</summary>
        private int DrawCornerBadge(Graphics g, Rectangle bar, int right, string text)
        {
            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            Size ts = TextRenderer.MeasureText(text, UiTheme.CaptionFont, Size.Empty, flags);
            var badge = new Rectangle(right - ts.Width - UiTheme.SmallGap, bar.Top + UiTheme.SmallGap, ts.Width + UiTheme.SmallGap, Math.Min(bar.Height - UiTheme.SmallGap, Math.Max(ts.Height, UiTheme.CaptionFont.Height)));
            if (badge.Left <= Math.Max(bar.Left, ContentLeft)) return right;
            FillBar(g, badge, Color.FromArgb(200, UiTheme.PreviewBackground));
            TextRenderer.DrawText(g, text, UiTheme.CaptionFont, badge, UiTheme.TimelineBarText, flags);
            return badge.Left - UiTheme.SmallGap / 2;
        }

        /// <summary>
        /// G68: hızı anahtarlı klibin üstüne ince hız eğrisi. Dikey eksen LOGARİTMİKtir: 1× (kesikli çizgi) çubuğun ortasındadır; yukarısı hızlı
        /// (en üst 10×), aşağısı yavaş (en alt 0,1×). Logaritma sayesinde "2 kat hızlı" ile "2 kat yavaş" ortadan eşit uzaklıkta görünür.
        /// </summary>
        private void DrawSpeedCurve(Graphics g, ItemInfo it, Rectangle r, int cw)
        {
            PointF[] pts = SpeedCurvePoints(it, r, cw);
            if (pts == null) return;
            GraphicsState saved = g.Save();
            g.SetClip(Rectangle.Intersect(r, new Rectangle(ContentLeft, r.Top, Math.Max(0, cw - ContentLeft), r.Height)), CombineMode.Intersect);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float mid = SpeedCurveY(1.0, r);
            using (var basePen = new Pen(Color.FromArgb(110, UiTheme.TimelineBarText)) { DashStyle = DashStyle.Dash }) g.DrawLine(basePen, r.Left, mid, r.Right, mid);
            using (var halo = new Pen(Color.FromArgb(170, UiTheme.PreviewBackground), 3.5f)) g.DrawLines(halo, pts);
            using (var pen = new Pen(UiTheme.TimelineMarker, 1.6f)) g.DrawLines(pen, pts);
            g.Restore(saved);
        }

        private static float SpeedCurveY(double speed, Rectangle r)
        {
            double t = (Math.Log10(Math.Max(0.1, Math.Min(10.0, speed))) + 1.0) / 2.0;   // 0,1× → 0, 1× → 0,5, 10× → 1
            return (float)(r.Bottom - UiTheme.SmallGap - t * (r.Height - UiTheme.SmallGap * 2));
        }

        private PointF[] SpeedCurvePoints(ItemInfo it, Rectangle r, int cw)
        {
            List<Keyframe> keys;
            if (it.Clip == null || it.Clip.IsImage || !it.Clip.Animations.TryGetValue("speed", out keys) || keys.Count == 0) return null;
            int x0 = Math.Max(r.Left, ContentLeft), x1 = Math.Min(r.Right, cw);
            if (x1 - x0 < 4) return null;
            var pts = new List<PointF>();
            for (int x = x0; ; x += 2)
            {
                int at = Math.Min(x, x1);
                double localMs = (at - r.Left) * 1000.0 / _pps;
                pts.Add(new PointF(at, SpeedCurveY(Animatable.Evaluate(it.Clip.Speed, keys, localMs), r)));
                if (at >= x1) break;
            }
            return pts.ToArray();
        }

        /// <summary>Test için: klibin çubuğundaki hız eğrisinin noktaları (hız anahtarı yoksa null).</summary>
        public PointF[] SpeedCurveOf(string id)
        {
            ItemInfo it = FindInfo(id);
            return it == null ? null : SpeedCurvePoints(it, BarRect(it), CanvasWidth);
        }

        /// <summary>
        /// Tek öğe seçiliyken ve hiç anahtarı yoksa çubuğun hemen altında ince ipucu. Tüm satırlardan SONRA çizilir
        /// (alttaki satırın çubuğu yazıyı örtmesin).
        /// </summary>
        private static string KeyframeHintText { get { return UiText.T("timeline.noKeyframeHint"); } }
        /// <summary>Test için ipucu metni.</summary>
        public static string KeyframeHintTextForTest { get { return KeyframeHintText; } }

        /// <summary>
        /// İpucunun çizileceği dikdörtgen: yalnız seçili öğenin KENDİ çubuğunun alt şeridi (öğenin izinin dışına, komşu izlerin üstüne taşmaz;
        /// görünür alana ve çubuğa kırpılır; yazının tamamı sığmıyorsa hiç çizilmez). İpucu yoksa Empty. Test bunu okur.
        /// </summary>
        public Rectangle KeyframeHintBounds
        {
            get
            {
                ItemInfo it = KeyframeHintItem();
                if (it == null) return Rectangle.Empty;
                Rectangle r = BarRect(it);
                RowInfo row = RowOf(it.Track);
                if (row == null || r.Bottom < HeaderHeight || r.Top > CanvasHeight) return Rectangle.Empty;
                int left = Math.Max(r.Left, ContentLeft), right = Math.Min(r.Right, CanvasWidth);
                int h = TextRenderer.MeasureText(KeyframeHintText, UiTheme.CaptionFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Height;
                int w = right - left - UiTheme.SmallGap * 2;
                if (w < UiTheme.Gap * 3 || r.Height < h + UiTheme.SmallGap) return Rectangle.Empty;
                int textW = TextRenderer.MeasureText(KeyframeHintText, UiTheme.CaptionFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + UiTheme.Gap;
                if (r.Height < h * 2 + UiTheme.SmallGap)
                {
                    // Alçak çubukta (yazı, efekt, ses) ipucu adın altına sığmaz: adın sağına geçer; orada da yer yoksa hiç çizilmez (G98: adın üstüne biniyordu)
                    int name = TextRenderer.MeasureText(BarText(it), UiTheme.BodyFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + UiTheme.Gap;
                    if (w - name < textW) return Rectangle.Empty;
                    return new Rectangle(left + UiTheme.SmallGap + name, r.Top + (r.Height - h) / 2, textW, h);
                }
                if (w < textW) return Rectangle.Empty;   // yarım ipucu bir şey anlatmaz (G98)
                Rectangle pill = new Rectangle(left + UiTheme.SmallGap, r.Bottom - h - 2, textW, h);
                pill.Intersect(new Rectangle(0, AbsY(row.Top), CanvasWidth, row.Height));   // izin dışına taşmasın
                return pill;
            }
        }

        /// <summary>Çubukta yazan ad.</summary>
        private string BarText(ItemInfo it)
        {
            if (it.Text != null) return Clip30(it.Text.Text);
            if (it.Effect == null) return CaptionOf(it.Id) ?? "";
            EffectDescriptor d = _effects != null ? _effects.Resolve(it.Effect.Effect) : null;
            return (d != null ? EffectText.Name(d) : it.Effect.Effect) + (string.IsNullOrEmpty(it.Effect.Label) ? "" : " · " + it.Effect.Label);
        }

        private void DrawKeyframeHint(Graphics g, int cw)
        {
            Rectangle pill = KeyframeHintBounds;
            if (pill.IsEmpty) return;
            FillBar(g, pill, Color.FromArgb(230, UiTheme.TimelineRuler));
            TextRenderer.DrawText(g, KeyframeHintText, UiTheme.CaptionFont, pill, UiTheme.TimelineRulerText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        /// <summary>İpucunun gösterileceği öğe: TEK öğe seçili, sürükleme yok ve hiç anahtarı yok; yoksa null.</summary>
        private ItemInfo KeyframeHintItem()
        {
            if (_session == null || _selected.Count != 1 || _mode != DragMode.None) return null;
            ItemInfo it = FindInfo(_selected[0]);
            return it == null || it.Anim == null || it.Anim.Animations.Count > 0 ? null : it;
        }

        /// <summary>Test için: "Keyframe yok — denetçideki ◆ ile eklenecek" ipucu şu an çubuğun altında görünüyor mu?</summary>
        public bool KeyframeHintVisible { get { return KeyframeHintItem() != null; } }

        private bool IsDiamondSelected(string ownerId, long tMs)
        {
            foreach (DiamondRef d in _selectedDiamonds) if (d.OwnerId == ownerId && d.TMs == tMs) return true;
            return false;
        }

        private void DrawDiamond(Graphics g, Point c, bool selected, bool onBar, bool faint = false)
        {
            if (c.X < ContentLeft - DiamondHalf || c.X > CanvasWidth + DiamondHalf) return;
            var pts = new[] { new Point(c.X, c.Y - DiamondHalf), new Point(c.X + DiamondHalf, c.Y), new Point(c.X, c.Y + DiamondHalf), new Point(c.X - DiamondHalf, c.Y) };
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // çubuğun üstünde beyaz (renkli zeminde okunur); kamera satırında (açık/koyu ruler zemini) temanın yazı rengi
            Color fill = selected ? UiTheme.Accent : onBar ? UiTheme.TimelineBarText : UiTheme.TimelineRulerText;
            Color edge = selected ? UiTheme.TimelineBarText : onBar ? Color.FromArgb(160, 0, 0, 0) : UiTheme.TimelineRuler;
            if (faint) { fill = Color.FromArgb(FaintDiamondAlpha, fill); edge = Color.FromArgb(FaintDiamondAlpha / 2, edge); }
            using (var b = new SolidBrush(fill))
                g.FillPolygon(b, pts);
            using (var pen = new Pen(edge, 1f))
                g.DrawPolygon(pen, pts);
            g.SmoothingMode = old;
        }

        // ---------------------------------------------------------------- Video / görüntü klibi

        /// <summary>
        /// Video klibi: küçük resimler klibin başından kesintisiz döşenir. Her döşemeye, ORTASININ KAYNAK zamanına en yakın kare konur
        /// (kırpılmış klip kaynağın doğru kısmını, hızlı klip daha seyrek kareyi gösterir). Altında klibin kendi dalga formu.
        /// Görüntü klibinde tek küçük resim tekrarlanır.
        /// </summary>
        private void DrawVisualClip(Graphics g, ItemInfo it, Rectangle bar, RowInfo row, int cw)
        {
            if (it.Clip.Generator != null) { DrawGeneratorClip(g, it, bar, cw); return; }   // G59
            ProjectDocument doc = _session.Document;
            ClipItem clip = it.Clip;
            MediaRef media = doc.FindMedia(clip.Media);
            MediaStripEntry entry = EntryOf(media);
            bool image = it.Kind == ItemKind.ImageClip;
            bool frozen = clip.FreezeAtMs.HasValue;   // G68
            Color fill = frozen ? FreezeBarColor : image ? ImageBarColor : UiTheme.TimelineVideoBar;
            FillBar(g, bar, fill);

            string file = media == null || string.IsNullOrEmpty(media.Path) ? "video"
                : ReferenceEquals(media, doc.Media) && !string.IsNullOrEmpty(MediaDisplayName) ? MediaDisplayName
                : Path.GetFileName(media.SourcePath ?? media.Path);
            file = ClipCaption(clip, file);   // G68: ❄ Donmuş / ⟲ ad
            int visLeft = Math.Max(bar.Left, ContentLeft), visRight = Math.Min(bar.Right, cw);

            if (entry != null && entry.Thumbs != null && entry.Thumbs.Count > 0 && visRight > visLeft)
            {
                Region oldClip = g.Clip;
                g.SetClip(Rectangle.Intersect(bar, new Rectangle(ContentLeft, bar.Top, cw - ContentLeft, bar.Height)), CombineMode.Intersect);
                int tw = entry.Thumbs[0].Width, th = entry.Thumbs[0].Height;
                int ty = bar.Top + (bar.Height - th) / 2;
                int first = bar.Left < ContentLeft ? (ContentLeft - bar.Left) / tw : 0;       // görünür alanın solundaki döşemeler atlanır
                bool constantSpeed = !clip.Animations.ContainsKey("speed");
                for (int k = first; ; k++)
                {
                    int x = bar.Left + k * tw;
                    if (x >= visRight) break;
                    int idx = 0;
                    if ((!image || frozen) && entry.ThumbIntervalMs > 0)
                    {
                        double localMs = (k * tw + tw / 2.0) * 1000.0 / _pps;        // döşemenin ortası klibin kaçıncı ms'sinde
                        double srcMs = frozen ? clip.FreezeAtMs.Value                // G68: donmuş parça hep aynı kare
                            : constantSpeed ? SourceAtConstantSpeed(clip, localMs) : Timeline.SourceMs(clip, clip.StartMs + (long)localMs);
                        idx = (int)Math.Round(srcMs / entry.ThumbIntervalMs);         // n. kare n·aralık anını gösterir
                        idx = Math.Max(0, Math.Min(entry.Thumbs.Count - 1, idx));
                    }
                    g.DrawImage(entry.Thumbs[idx], x, ty, tw, th);                    // önceden ölçeklenmiş: çizimde ölçekleme yok
                }
                g.Clip = oldClip;
                oldClip.Dispose();

                // Dosya adı küçük resimlerin üstünde de okunsun: klip renginde küçük hap
                Size ts = TextRenderer.MeasureText(file, UiTheme.CaptionFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int pillW = Math.Min(ts.Width + UiTheme.Gap, Math.Max(0, visRight - visLeft - UiTheme.SmallGap * 2));
                if (pillW > UiTheme.Gap)
                {
                    Rectangle pill = new Rectangle(visLeft + UiTheme.SmallGap, bar.Top + UiTheme.SmallGap, pillW, ts.Height);
                    FillBar(g, pill, frozen ? fill : Color.FromArgb(190, UiTheme.PreviewBackground));   // koyu hap: her resmin üstünde okunur
                    TextRenderer.DrawText(g, file, UiTheme.CaptionFont, pill, UiTheme.TimelineBarText, LeftText | TextFormatFlags.HorizontalCenter);
                    _nameRects.Add(pill);
                }
            }
            else
            {
                Rectangle tr = new Rectangle(visLeft + UiTheme.SmallGap, bar.Top, Math.Max(0, visRight - visLeft - UiTheme.SmallGap), bar.Height);
                string state = entry != null && entry.Loading ? UiText.T("timeline.thumbsLoading") : entry != null && entry.Error != null ? UiText.T("timeline.thumbsFailed") : null;
                if (state == null) { TextRenderer.DrawText(g, file, UiTheme.BodyFont, tr, UiTheme.TimelineBarText, LeftText); NoteName(file, UiTheme.BodyFont, tr); }
                else
                {
                    // ad üstte, durum altında ince yazı
                    Rectangle upper = new Rectangle(tr.X, tr.Y, tr.Width, tr.Height / 2);
                    Rectangle lower = new Rectangle(tr.X, tr.Y + tr.Height / 2, tr.Width, tr.Height - tr.Height / 2);
                    TextRenderer.DrawText(g, file, UiTheme.BodyFont, upper, UiTheme.TimelineBarText, LeftText);
                    TextRenderer.DrawText(g, state, UiTheme.CaptionFont, lower, UiTheme.TimelineBarText, LeftText);
                }
            }

            if (row.HasAudioPart && !image) DrawClipWave(g, it, WaveRect(it, row), entry, media, cw, true);
        }

        /// <summary>Sabit hızlı klipte yerel ms'nin kaynaktaki yeri (G68: ters klipte sondan geriye).</summary>
        private static double SourceAtConstantSpeed(ClipItem clip, double localMs)
        {
            return clip.Reverse ? Math.Max(0.0, clip.OutMs - localMs * clip.Speed) : clip.InMs + localMs * clip.Speed;
        }

        // ---------------------------------------------------------------- Ses klibi + dalga formu

        private void DrawAudioClip(Graphics g, ItemInfo it, Rectangle bar, int cw)
        {
            ProjectDocument doc = _session.Document;
            MediaRef media = doc.FindMedia(it.Clip.Media);
            MediaStripEntry entry = EntryOf(media);
            FillBar(g, bar, AudioBarColor);
            DrawClipWave(g, it, bar, entry, media, cw, false);
            string file = ClipCaption(it.Clip, media == null || string.IsNullOrEmpty(media.Path) ? UiText.T("timeline.audioFallbackName") : Path.GetFileName(media.SourcePath ?? media.Path));
            int visLeft = Math.Max(bar.Left, ContentLeft), visRight = Math.Min(bar.Right, cw);
            Rectangle tr = new Rectangle(visLeft + UiTheme.SmallGap, bar.Top, Math.Max(0, visRight - visLeft - UiTheme.SmallGap), UiTheme.RowHeight / 2 + 1);
            TextRenderer.DrawText(g, file, UiTheme.CaptionFont, tr, UiTheme.TimelineBarText, LeftText);
            NoteName(file, UiTheme.CaptionFont, tr);
        }

        /// <summary>
        /// Klibin dalga formu: her piksel sütunu için o sütunun KAYNAK zaman aralığındaki en büyük tepe, ortadan yukarı-aşağı simetrik çizgi.
        /// Tepe kullanılır çünkü vuruş (davul, alkış) kısa ve sivridir: ortalama alınırsa çevresindeki sessizlikle karışıp kaybolur.
        /// Kırpılmış/hızlı klipte sütunun kaynak zamanı klibin in/out'una ve hızına göre bulunur.
        /// </summary>
        private void DrawClipWave(Graphics g, ItemInfo it, Rectangle r, MediaStripEntry entry, MediaRef media, int cw, bool ownBackground)
        {
            if (r.Height < 4 || r.Width < 1) return;
            int visLeft = Math.Max(r.Left, ContentLeft), visRight = Math.Min(r.Right, cw);
            if (visRight <= visLeft) return;
            if (ownBackground)
            {
                // videonun ses bölümü: koyu zemin (küçük resim şeridinden ayrışsın)
                using (var b = new SolidBrush(UiTheme.TimelineRuler)) g.FillRectangle(b, visLeft, r.Top, visRight - visLeft, r.Height);
                using (var pen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(pen, visLeft, r.Top, visRight, r.Top);
            }
            Rectangle textRect = new Rectangle(visLeft + UiTheme.SmallGap, r.Top, Math.Max(0, visRight - visLeft - UiTheme.SmallGap), r.Height);
            Waveform wave = entry != null ? entry.Wave : null;
            if (wave == null)
            {
                string state = entry != null && entry.Loading ? UiText.T("timeline.waveLoading") : entry != null && entry.Error != null ? UiText.T("timeline.audioUnreadable") : null;
                if (state != null) TextRenderer.DrawText(g, state, UiTheme.CaptionFont, textRect, UiTheme.TimelineRulerText, LeftText);
                return;
            }
            float[] peaks = wave.Peaks;
            if (peaks.Length == 0)
            {
                TextRenderer.DrawText(g, UiText.T("timeline.noAudio"), UiTheme.CaptionFont, textRect, UiTheme.TimelineRulerText, LeftText);
                return;
            }

            ClipItem clip = it.Clip;
            bool constantSpeed = !clip.Animations.ContainsKey("speed");
            int mid = r.Top + r.Height / 2;
            double half = (r.Height - UiTheme.SmallGap) / 2.0;
            using (var midPen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(midPen, visLeft, mid, visRight, mid);
            using (var pen = new Pen(WaveColor))
                for (int x = visLeft; x < visRight; x++)
                {
                    double l0 = (x - r.Left) * 1000.0 / _pps, l1 = (x + 1 - r.Left) * 1000.0 / _pps;     // sütunun klip içindeki ms aralığı
                    double s0, s1;
                    if (constantSpeed) { s0 = SourceAtConstantSpeed(clip, l0); s1 = SourceAtConstantSpeed(clip, l1); }
                    else { s0 = Timeline.SourceMs(clip, clip.StartMs + (long)l0); s1 = Timeline.SourceMs(clip, clip.StartMs + (long)l1); }
                    if (s1 < s0) { double swap = s0; s0 = s1; s1 = swap; }   // G68: ters klipte kaynak geriye akar
                    int b0 = (int)Math.Floor(s0 / 1000.0 * wave.BucketsPerSecond);
                    int b1 = Math.Max(b0 + 1, (int)Math.Ceiling(s1 / 1000.0 * wave.BucketsPerSecond));
                    if (b0 >= peaks.Length) { if (clip.Reverse) continue; break; }
                    if (b1 > peaks.Length) b1 = peaks.Length;
                    float peak = 0;
                    for (int b = Math.Max(0, b0); b < b1; b++) if (peaks[b] > peak) peak = peaks[b];
                    int len = (int)Math.Round(peak * half);                 // tepe 1 = bölümün yarı yüksekliği
                    if (len > 0) g.DrawLine(pen, x, mid - len, x, mid + len);
                }
        }

        // ---------------------------------------------------------------- Hayaletler ve rehberler

        private void DrawGhosts(Graphics g, int cw)
        {
            if (_mode != DragMode.None && _dragStarted)
            {
                foreach (GhostItem gh in _ghosts)
                {
                    if (gh.Row == null) continue;
                    Rectangle r = GhostRect(gh);
                    Color c = gh.Ok ? UiTheme.TimelineGhost : UiTheme.Danger;
                    if (gh.LineY >= 0) FillBar(g, r, Color.FromArgb(150, UiTheme.Accent));   // yeni katmandaki yerini dolu göster
                    using (var pen = new Pen(c, 2f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, r);
                }
                if (_mode == DragMode.Marquee)
                {
                    Rectangle mr = MarqueeRect();
                    using (var b = new SolidBrush(Color.FromArgb(40, UiTheme.Accent))) g.FillRectangle(b, mr);
                    using (var pen = new Pen(UiTheme.Accent) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, mr);
                }
                if (_mode == DragMode.Diamond)
                    foreach (DiamondRef d in _selectedDiamonds)
                    {
                        long to = Math.Max(0, d.TMs + _diamondDeltaMs);
                        if (d.OwnerId == CameraData.Id)
                        {
                            RowInfo cam = _rows.FirstOrDefault(r => r.IsCamera);
                            if (cam != null) DrawDiamondGhost(g, CameraDiamondCenter(cam, to));
                        }
                        else
                        {
                            ItemInfo it = FindInfo(d.OwnerId);
                            if (it != null) DrawDiamondGhost(g, DiamondCenter(it, to));
                        }
                    }
            }
            if (_guideMs >= 0)
                using (var pen = new Pen(UiTheme.TimelineSnapGuide))
                {
                    int x = XAtMs(_guideMs);
                    g.DrawLine(pen, x, HeaderHeight, x, CanvasHeight);
                }
            if (_dropActive)
                using (var pen = new Pen(UiTheme.TimelineGhost, 2f) { DashStyle = DashStyle.Dash })
                {
                    int x = XAtMs(_dropMs);
                    g.DrawLine(pen, x, HeaderHeight, x, CanvasHeight);
                    RowInfo row = _dropRow;
                    if (row != null)
                    {
                        int y = AbsY(row.Top), h = row.MainHeight;
                        g.DrawRectangle(pen, x, y + UiTheme.SmallGap / 2, UiTheme.ButtonWidth, h - UiTheme.SmallGap);
                    }
                }
        }

        private void DrawDiamondGhost(Graphics g, Point c)
        {
            var pts = new[] { new Point(c.X, c.Y - DiamondHalf), new Point(c.X + DiamondHalf, c.Y), new Point(c.X, c.Y + DiamondHalf), new Point(c.X - DiamondHalf, c.Y) };
            using (var pen = new Pen(UiTheme.TimelineGhost, 2f)) g.DrawPolygon(pen, pts);
        }

        // ---------------------------------------------------------------- İz başlığı sütunu

        private void DrawHeaderColumn(Graphics g)
        {
            ProjectDocument doc = _session.Document;
            Rectangle col = new Rectangle(0, HeaderHeight, ContentLeft, ViewHeight);
            g.SetClip(col);
            using (var b = new SolidBrush(UiTheme.TimelineRuler)) g.FillRectangle(b, col);
            foreach (RowInfo row in _rows)
            {
                Rectangle h = HeaderRect(row);
                if (h.Bottom < HeaderHeight || h.Top > CanvasHeight) continue;
                using (var pen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(pen, 0, h.Bottom - 1, ContentLeft, h.Bottom - 1);
                if (row.IsCamera)
                {
                    TextRenderer.DrawText(g, UiText.T("timeline.camera"), UiTheme.CaptionFont, new Rectangle(UiTheme.Space3, h.Top, ContentLeft - UiTheme.Space3, h.Height), UiTheme.TimelineRulerText, LeftText);
                    continue;
                }
                // Yalnız ad: dosya adı klibin üstünde zaten yazıyor, dar sütunda "Gece yolu.m…" diye kesiliyordu; tamamı ipucunda (G98).
                Track t = row.Track;
                TextRenderer.DrawText(g, TrackName(t), UiTheme.BodyFont, HeaderName(row), t.Hidden ? UiTheme.MutedText : UiTheme.Text, LeftText | TextFormatFlags.NoPadding);
                DrawHeaderButton(g, HeaderButton(row, HeaderPart.Mute), "M", t.Muted);
                DrawHeaderButton(g, HeaderButton(row, HeaderPart.Solo), "S", t.Solo);
                DrawHeaderButton(g, HeaderButton(row, HeaderPart.Delete), UiText.T("common.delete"), false);
                DrawHeaderIcon(g, HeaderButton(row, HeaderPart.Lock), t.Locked ? "\uE72E" : "\uE785", t.Locked);
                DrawHeaderIcon(g, HeaderButton(row, HeaderPart.Hide), t.Hidden ? "\uED1A" : "\uE7B3", t.Hidden);
                DrawHeaderIcon(g, HeaderButton(row, HeaderPart.Add), "\uE710", false);
            }
            foreach (BlankRow b in _blankRows)
            {
                var h = new Rectangle(0, AbsY(b.Top), ContentLeft, b.Height);
                using (var pen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(pen, 0, h.Bottom - 1, ContentLeft, h.Bottom - 1);
                TextRenderer.DrawText(g, KindName(b.Kind), UiTheme.BodyFont, new Rectangle(UiTheme.Space3, h.Top, ContentLeft - UiTheme.Space3, h.Height), UiTheme.Text, LeftText | TextFormatFlags.NoPadding);
            }
            DrawAddLayer(g);
            // sürükleyip sıralama göstergesi başlıkta da görünsün
            g.ResetClip();
            using (var pen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(pen, ContentLeft - 1, HeaderHeight, ContentLeft - 1, CanvasHeight);
        }

        /// <summary>Başlıktaki simge düğmesi (Kilit, Göz): Segoe MDL2 glifi; etkinken vurgu zeminli.</summary>
        private void DrawHeaderIcon(Graphics g, Rectangle r, string glyph, bool active)
        {
            if (r.IsEmpty) return;
            Color fore = active ? UiTheme.AccentText : UiTheme.TimelineRulerText;
            if (active) FillBar(g, r, UiTheme.Accent);   // kapalıyken yalnız simge: başlık sütunu sakin kalır
            TextRenderer.DrawText(g, glyph, UiTheme.IconFont(UiTheme.IconGlyphSmallSize), r, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        private void DrawHeaderButton(Graphics g, Rectangle r, string text, bool active)
        {
            if (r.IsEmpty) return;
            Color fore = active ? UiTheme.AccentText : UiTheme.TimelineRulerText;
            if (active) FillBar(g, r, UiTheme.Accent);   // kapalıyken yalnız simge: başlık sütunu sakin kalır
            TextRenderer.DrawText(g, text, UiTheme.CaptionFont, r, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        // ---------------------------------------------------------------- Cetvel, işaretler, oynatma kafası

        private void DrawHeader(Graphics g, int cw, long firstTick, long step)
        {
            using (var b = new SolidBrush(UiTheme.TimelineRuler)) g.FillRectangle(b, 0, 0, cw, HeaderHeight);
            g.SetClip(new Rectangle(ContentLeft, 0, Math.Max(0, cw - ContentLeft), HeaderHeight));
            using (var pen = new Pen(UiTheme.TimelineGrid))
            {
                for (long t = firstTick; XAtMs(t) < cw; t += step)
                {
                    int x = XAtMs(t);
                    g.DrawLine(pen, x, UiTheme.TimelineRulerHeight - UiTheme.Gap, x, UiTheme.TimelineRulerHeight);
                    // ara çentikler: yakınlaştıkça sıklaşır (etiketler arası ≥ 60 px kalır; çentikler arası ≥ 12 px)
                    foreach (int div in new[] { 10, 5, 4, 2 })
                    {
                        double sub = step * _pps / 1000.0 / div;
                        if (sub < 12) continue;
                        for (int k = 1; k < div; k++)
                        {
                            int mx = x + (int)Math.Round(sub * k);
                            g.DrawLine(pen, mx, UiTheme.TimelineRulerHeight - UiTheme.SmallGap, mx, UiTheme.TimelineRulerHeight);
                        }
                        break;
                    }
                    TextRenderer.DrawText(g, FormatTime(t), UiTheme.BodyFont, new Rectangle(x + 2, 0, (int)(step * _pps / 1000.0), UiTheme.TimelineRulerHeight - UiTheme.SmallGap),
                        UiTheme.TimelineRulerText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                }
            }
            DrawBeatLines(g, cw, true);   // G46: cetvelin alt şeridinde vuruş çizgileri
            DrawBeatPlaces(g, cw, true);
            // işaret bayrakları
            foreach (Marker m in _session.Document.Markers)
            {
                int x = XAtMs(m.AtMs);
                if (x < ContentLeft - UiTheme.ButtonWidth || x > cw) continue;
                using (var b = new SolidBrush(UiTheme.TimelineMarker))
                using (var pen = new Pen(UiTheme.TimelineMarker))
                {
                    g.DrawLine(pen, x, UiTheme.TimelineRulerHeight, x, HeaderHeight);
                    g.FillPolygon(b, new[]
                    {
                        new Point(x, UiTheme.TimelineRulerHeight + 1),
                        new Point(x + UiTheme.Gap, UiTheme.TimelineRulerHeight + UiTheme.Gap / 2 + 1),
                        new Point(x, UiTheme.TimelineRulerHeight + UiTheme.Gap + 1)
                    });
                }
            }
            foreach (MarkerLabelInfo label in MarkerLabels())
                TextRenderer.DrawText(g, label.Text, UiTheme.BodyFont, label.Bounds, UiTheme.TimelineMarker, MarkerLabelFlags | TextFormatFlags.PreserveGraphicsClipping);
            g.ResetClip();
            using (var pen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(pen, 0, HeaderHeight - 1, cw, HeaderHeight - 1);
        }

        // ---------------------------------------------------------------- İşaret adları (G72)

        private const TextFormatFlags MarkerLabelFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
            | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

        /// <summary>Cetvelde yazılan bir işaret adı: hangi işaret, yazılan metin ve kapladığı yer.</summary>
        public sealed class MarkerLabelInfo
        {
            public string Id { get; internal set; }
            /// <summary>İşaretin adı (adsızsa kimliği); sığmıyorsa çizimde sonu "…" olur.</summary>
            public string Text { get; internal set; }
            public Rectangle Bounds { get; internal set; }
            public bool Shortened { get; internal set; }
        }

        /// <summary>
        /// Görünen işaret adlarının yeri. Gözle: her ad kendi bayrağının sağına yazılır ve bir SONRAKİ işaretin çizgisinde biter; yer daralırsa sonu "…"
        /// ile kısalır, bir iki harf bile sığmıyorsa hiç yazılmaz (bayrak yine görünür). Böylece adlar ne birbirinin ne de bayrakların üstüne biner.
        /// Aynı noktadaki işaretlerden yalnız biri (varsa adlı olan) yazılır.
        /// </summary>
        public IList<MarkerLabelInfo> MarkerLabels()
        {
            var result = new List<MarkerLabelInfo>();
            if (_session == null) return result;
            int cw = CanvasWidth, maxWidth = UiTheme.ButtonWidth + UiTheme.ButtonWidth / 2;
            var measure = new Size(int.MaxValue, UiTheme.RowHeight);
            int minWidth = TextRenderer.MeasureText("W…", UiTheme.BodyFont, measure, MarkerLabelFlags).Width;
            List<Marker> sorted = _session.Document.Markers.OrderBy(m => XAtMs(m.AtMs)).ThenBy(m => string.IsNullOrEmpty(m.Label) ? 0 : 1).ToList();
            for (int i = 0; i < sorted.Count; i++)
            {
                Marker m = sorted[i];
                int left = XAtMs(m.AtMs) + UiTheme.Gap + 2;
                int right = Math.Min(cw, left + maxWidth);
                if (i + 1 < sorted.Count) right = Math.Min(right, XAtMs(sorted[i + 1].AtMs) - UiTheme.SmallGap);
                if (right <= ContentLeft || left >= cw) continue;
                string text = string.IsNullOrEmpty(m.Label) ? m.Id : m.Label;
                int need = TextRenderer.MeasureText(text, UiTheme.BodyFont, measure, MarkerLabelFlags).Width;
                int room = right - left;
                if (need > room && room < minWidth) continue;
                result.Add(new MarkerLabelInfo
                {
                    Id = m.Id, Text = text, Shortened = need > room,
                    Bounds = new Rectangle(left, UiTheme.TimelineRulerHeight, Math.Min(need, room), UiTheme.TimelineMarkerHeight)
                });
            }
            return result;
        }

        private void DrawPlayhead(Graphics g, int cw, int bottom)
        {
            int x = XAtMs(PlayheadNow);
            if (x < ContentLeft || x >= cw) return;
            // Oynatma kafası: 2 px çizgi + cetvelin üstünde aşağı sivrilen küçük tutamak (G98: yazı renginde; kırmızı yalnız hata/silme)
            SmoothingMode oldMode = g.SmoothingMode;
            RoundRect.Smooth(g);
            using (var pen = new Pen(UiTheme.TimelinePlayhead, 2f))
            {
                // Çizgi bir adın üstünden geçerken orada kesilir (G98 Aşama 2): "Dağ.jpg" ve "GÜN BATIMI" okunur kalır
                int y = 0;
                foreach (Rectangle n in _nameRects.Where(r => x >= r.Left - 2 && x <= r.Right + 1).OrderBy(r => r.Top))
                {
                    if (n.Top > y) g.DrawLine(pen, x, y, x, Math.Min(bottom, n.Top));
                    y = Math.Max(y, n.Bottom);
                }
                if (y < bottom) g.DrawLine(pen, x, y, x, bottom);
            }
            float half = UiTheme.PlayheadHandleSize / 2f;
            using (var b = new SolidBrush(UiTheme.TimelinePlayhead))
            {
                RoundRect.Fill(g, new RectangleF(x - half, 1f, 2 * half, half * 1.6f), 3f, UiTheme.TimelinePlayhead);
                g.FillPolygon(b, new[] { new PointF(x - half, half * 1.4f), new PointF(x + half, half * 1.4f), new PointF(x, half * 2.6f) });
            }
            g.SmoothingMode = oldMode;
        }
    }
}
