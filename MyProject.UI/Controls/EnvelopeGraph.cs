using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Zarfın (envelope) resmi: yatay eksen zaman (0 … yükseliş + tutma + sönüm, ms), dikey eksen efektin gücü (uEnv, 0…1).
    /// Eğri, motorun render sırasında kullandığı AYNI fonksiyonla (EnvelopeSpec.Evaluate) örneklenir: ekranda gördüğün şekil,
    /// videoda efektin gerçekten izlediği şekildir. Accent çizgi + altında %20 Accent dolgu; yükseliş ve tutma bitişlerinde
    /// ince dikey çizgi, altlarında süre etiketleri.
    ///
    /// G38: üç sürüklenebilir tutamak — yükseliş tepesi (x = yükseliş), tutma sonu (x = yükseliş + tutma), sönüm sonu
    /// (x = toplam). Yatay sürükleme süreyi değiştirir (Shift = 1/10 ince), süre 0'ın altına inmez. Sürüklerken yatay ölçek
    /// dondurulur: tutamak imlecin altında kalır (toplam süre değişip eğri yeniden ölçeklenseydi nokta imleçten kaçardı).
    /// ValueChanged canlı (her harekette), ValueCommitted fare bırakılınca bir kez.
    /// </summary>
    public class EnvelopeGraph : Control, IThemeAware
    {
        /// <summary>Eğri en az bu kadar noktadan çizilir (yumuşak görünsün; sekme/bounce eğrisinde köşe kalmasın).</summary>
        public const int MinSamples = 96;

        private int _attackMs = 40;
        private int _holdMs;
        private int _decayMs = 300;
        private string _curve = "exp";
        private string _attackCurve = EnvelopeSpec.DefaultAttackCurve;
        private PulseSpec _pulse;
        private double _holdEnd = EnvelopeSpec.DefaultHoldEndLevel;
        private string _holdCurve = EnvelopeSpec.DefaultHoldCurve;
        private double _vMax = 1.0;      // dikey ölçeğin tepesi: 1 (taşma yok) ya da 1,25 (back/elastic gibi aşan eğriler: kırpma sınırı görünsün)

        /// <summary>Tutamak dizinleri.</summary>
        public const int AttackHandle = 0, HoldHandle = 1, DecayHandle = 2;
        private static string[] HandleNames { get { return new[] { UiText.T("params.attack"), UiText.T("params.hold"), UiText.T("params.decay") }; } }
        private const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, MK_SHIFT = 0x0004;

        private readonly ToolTip _tip = new ToolTip();
        private bool _editable = true;
        private int _hoverHandle = -1;
        private int _dragHandle = -1;
        private int _dragStartMs;
        private double _dragMsPerPx;
        private double _dragTotal;       // sürüklerken dondurulan yatay ölçek (ms)
        private double _dragRaw;
        private int _lastX;
        private int _msgKeys;
        private string _tipShown = string.Empty;

        /// <summary>Kullanıcı bir tutamağı sürükledi (her harekette).</summary>
        public event EventHandler ValueChanged;
        /// <summary>Kullanıcı tutamağı bıraktı (değiştirdiyse, sürükleme başına bir kez).</summary>
        public event EventHandler ValueCommitted;

        public EnvelopeGraph()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            Height = UiTheme.EnvelopeGraphHeight;
            AccessibleName = UiText.T("curve.envelopeGraph");
            AccessibleRole = AccessibleRole.Graphic;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.EnvelopeGraphHeight); } }

        [DefaultValue(40)]
        public int AttackMs { get { return _attackMs; } set { _attackMs = Math.Max(0, value); Invalidate(); } }

        [DefaultValue(0)]
        public int HoldMs { get { return _holdMs; } set { _holdMs = Math.Max(0, value); Invalidate(); } }

        [DefaultValue(300)]
        public int DecayMs { get { return _decayMs; } set { _decayMs = Math.Max(0, value); Invalidate(); } }

        /// <summary>SÖNÜM eğrisi.</summary>
        [DefaultValue("exp")]
        public string Curve { get { return _curve; } set { _curve = value ?? "exp"; UpdateScale(); Invalidate(); } }

        /// <summary>YÜKSELİŞ eğrisi (varsayılan outQuad).</summary>
        [DefaultValue("outQuad")]
        public string AttackCurve { get { return _attackCurve; } set { _attackCurve = value ?? EnvelopeSpec.DefaultAttackCurve; UpdateScale(); Invalidate(); } }

        /// <summary>Tutmadaki nabız (null = düz tutma).</summary>
        [Browsable(false)]
        public PulseSpec HoldPulse { get { return _pulse; } set { _pulse = value; UpdateScale(); Invalidate(); } }

        /// <summary>Tutma sonu seviyesi (varsayılan 1 = düz tutma).</summary>
        [Browsable(false)]
        public double HoldEndLevel { get { return _holdEnd; } set { _holdEnd = value; UpdateScale(); Invalidate(); } }

        /// <summary>Tutma eğrisi (1'den HoldEndLevel'e; varsayılan linear).</summary>
        [Browsable(false)]
        public string HoldCurve { get { return _holdCurve; } set { _holdCurve = value ?? EnvelopeSpec.DefaultHoldCurve; UpdateScale(); Invalidate(); } }

        /// <summary>Dört değeri tek seferde verir (tek yeniden çizim). Yükseliş eğrisi ve nabız korunur.</summary>
        public void SetEnvelope(int attackMs, int holdMs, int decayMs, string curve)
        {
            SetEnvelope(attackMs, holdMs, decayMs, curve, _attackCurve, _pulse);
        }

        /// <summary>Bütün zarfı tek seferde verir (iki eğri + nabız).</summary>
        public void SetEnvelope(int attackMs, int holdMs, int decayMs, string curve, string attackCurve, PulseSpec pulse)
        {
            _attackMs = Math.Max(0, attackMs);
            _holdMs = Math.Max(0, holdMs);
            _decayMs = Math.Max(0, decayMs);
            _curve = curve ?? "exp";
            _attackCurve = attackCurve ?? EnvelopeSpec.DefaultAttackCurve;
            _pulse = pulse;
            UpdateScale();
            Invalidate();
        }

        /// <summary>Bütün zarfı verir (iki eğri + nabız + tutma sonu seviyesi ve eğrisi).</summary>
        public void SetEnvelope(int attackMs, int holdMs, int decayMs, string curve, string attackCurve, PulseSpec pulse, double holdEndLevel, string holdCurve)
        {
            _holdEnd = holdEndLevel;
            _holdCurve = holdCurve ?? EnvelopeSpec.DefaultHoldCurve;
            SetEnvelope(attackMs, holdMs, decayMs, curve, attackCurve, pulse);
        }

        private EnvelopeSpec Spec()
        {
            return new EnvelopeSpec { AttackMs = _attackMs, HoldMs = _holdMs, DecayMs = _decayMs, Curve = _curve, AttackCurve = _attackCurve, HoldPulse = _pulse, HoldEndLevel = _holdEnd, HoldCurve = _holdCurve };
        }

        /// <summary>Eğri 1'i aşıyorsa (back/elastic) dikey ölçek 1,25'e (kırpma sınırı) uzar; aksi hâlde 0..1 kalır (eski görünüm değişmez).</summary>
        private void UpdateScale()
        {
            double max = 1.0;
            if (TotalMs > 0)
            {
                EnvelopeSpec spec = Spec();
                foreach (double t in SampleTimes()) max = Math.Max(max, spec.Evaluate(t));
            }
            _vMax = max > 1.0 + 1e-9 ? EnvelopeSpec.MaxValue : 1.0;
        }

        /// <summary>Dikey ölçeğin tepesi: 1 ya da (aşmalı eğride) 1,25.</summary>
        [Browsable(false)]
        public double ValueMax { get { return _vMax; } }

        public void ApplyTheme() { Invalidate(); }

        /// <summary>false: tutamaklar çizilmez ve sürüklenmez (yalnız resim).</summary>
        [DefaultValue(true)]
        public bool Editable { get { return _editable; } set { _editable = value; Invalidate(); } }

        /// <summary>Fare şu an tutamak sürüklüyor mu?</summary>
        [Browsable(false)]
        public bool IsDragging { get { return _dragHandle >= 0; } }

        /// <summary>Şu an gösterilen ipucu metni ("Yükseliş 40 ms"; tutamak üstünde değilse boş) — test için.</summary>
        [Browsable(false)]
        public string HoverText { get { return _tipShown; } }

        // ---------------------------------------------------------------- Geometri

        private int TotalMs { get { return _attackMs + _holdMs + _decayMs; } }

        /// <summary>Çizimde kullanılan toplam süre: sürüklerken dondurulmuş ölçek (eğri imlecin altından kaçmasın).</summary>
        private double ScaleMs { get { return _dragHandle >= 0 ? Math.Max(_dragTotal, TotalMs) : TotalMs; } }

        /// <summary>Tutamağın merkezi (denetim pikseli): yükseliş ve tutma sonu tepede (1.0), sönüm sonu tabanda (0).</summary>
        public PointF HandleCenter(int handle)
        {
            switch (handle)
            {
                case AttackHandle: return ToPixel(_attackMs, 1);
                case HoldHandle: return ToPixel(_attackMs + _holdMs, _holdEnd);   // tutma sonu: tutma seviyesinin bittiği yer (varsayılan 1 = tepe)
                default: return ToPixel(TotalMs, 0);
            }
        }

        /// <summary>Noktanın üstündeki tutamak (yoksa -1). Üst üste binenlerden en yakını, eşitlikte soldaki (yükseliş).</summary>
        public int HandleAt(Point p)
        {
            if (!_editable) return -1;
            int best = -1;
            double bestD = UiTheme.EnvelopeHandleHitPx * UiTheme.EnvelopeHandleHitPx;
            for (int i = AttackHandle; i <= DecayHandle; i++)
            {
                PointF c = HandleCenter(i);
                double dx = p.X - c.X, dy = p.Y - c.Y, d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private int HandleMs(int handle)
        {
            return handle == AttackHandle ? _attackMs : handle == HoldHandle ? _holdMs : _decayMs;
        }

        private string HandleText(int handle)
        {
            return HandleNames[handle] + " " + HandleMs(handle).ToString(CultureInfo.InvariantCulture) + " ms";
        }

        // ---------------------------------------------------------------- Fare

        /// <summary>Shift durumu fare mesajının wParam'ından (MK_SHIFT) okunur — mesajın üretildiği anki tuş durumu.</summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEMOVE || m.Msg == WM_LBUTTONDOWN) _msgKeys = (int)((long)m.WParam & 0xFFFF);
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            int h = HandleAt(e.Location);
            if (h < 0) return;
            _dragHandle = h;
            _lastX = e.X;
            _dragStartMs = HandleMs(h);
            _dragRaw = _dragStartMs;
            _dragTotal = Math.Max(TotalMs, 100);
            _dragMsPerPx = _dragTotal / Math.Max(1f, PlotRect.Width);
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragHandle >= 0)
            {
                int dx = e.X - _lastX;
                _lastX = e.X;
                if (dx != 0)
                {
                    double perPx = _dragMsPerPx * ((_msgKeys & MK_SHIFT) != 0 ? UiTheme.ScrubFineFactor : 1.0);
                    _dragRaw = Math.Max(0, _dragRaw + dx * perPx);
                    int ms = (int)Math.Round(_dragRaw);
                    if (ms != HandleMs(_dragHandle))
                    {
                        if (_dragHandle == AttackHandle) _attackMs = ms;
                        else if (_dragHandle == HoldHandle) _holdMs = ms;
                        else _decayMs = ms;
                        Invalidate();
                        var h = ValueChanged;
                        if (h != null) h(this, EventArgs.Empty);
                    }
                }
                ShowTip(HandleText(_dragHandle));
                return;
            }
            int over = HandleAt(e.Location);
            if (over != _hoverHandle) { _hoverHandle = over; Invalidate(); }
            Cursor = over >= 0 ? Cursors.SizeWE : Cursors.Default;
            ShowTip(over >= 0 ? HandleText(over) : string.Empty);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) EndDrag();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) EndDrag();
        }

        private void EndDrag()
        {
            if (_dragHandle < 0) return;
            bool changed = HandleMs(_dragHandle) != _dragStartMs;
            _dragHandle = -1;
            if (Capture) Capture = false;
            Invalidate();
            if (!changed) return;
            var h = ValueCommitted;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragHandle >= 0) return;
            if (_hoverHandle >= 0) { _hoverHandle = -1; Invalidate(); }
            ShowTip(string.Empty);
        }

        private void ShowTip(string text)
        {
            if (text == _tipShown) return;
            _tipShown = text;
            _tip.SetToolTip(this, text);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }

        private static int LabelHeight { get { return TextRenderer.MeasureText("0", UiTheme.CaptionFont).Height; } }

        /// <summary>Eğrinin çizildiği dikdörtgen (altında etiket şeridi kalır). Tepe (1.0) üst kenar, taban (0.0) alt kenardır.</summary>
        public RectangleF PlotRect
        {
            get
            {
                // Tutamak (yarıçap + büyüme) kenarda kesilmesin diye düzenlenebilirken kenar boşluğu Space2
                float pad = _editable ? UiTheme.Space2 : UiTheme.Space1;
                float top = pad;
                float bottom = Height - LabelHeight - UiTheme.Space1;
                return new RectangleF(pad, top, Math.Max(1, Width - 2 * pad), Math.Max(1, bottom - top));
            }
        }

        /// <summary>Zaman (ms) ve değer (0…1) → denetim pikseli.</summary>
        public PointF ToPixel(double ms, double value)
        {
            RectangleF r = PlotRect;
            double total = ScaleMs;
            float x = r.Left + (total <= 0 ? 0f : (float)(ms / total * r.Width));
            float y = r.Bottom - (float)(value / _vMax * r.Height);
            return new PointF(x, y);
        }

        /// <summary>
        /// Örnek zamanları: 0…toplam arası eşit aralıklı ≥ MinSamples nokta + yükseliş ve tutma bitişleri (köşeler tam yerinde olsun).
        /// </summary>
        public List<double> SampleTimes()
        {
            var times = new List<double>();
            double total = TotalMs;
            if (total <= 0) { times.Add(0); return times; }
            int n = MinSamples;
            if (_pulse != null) n = Math.Max(n, Math.Min(2000, (int)(total / 1000.0 * _pulse.Hz * 16) + 1));   // nabız dalgası köşelenmesin: periyot başına ≥ 16 nokta
            for (int i = 0; i < n; i++) times.Add(total * i / (n - 1));
            times.Add(_attackMs);
            times.Add(_attackMs + _holdMs);
            times.Sort();
            var unique = new List<double>();
            foreach (double t in times) if (unique.Count == 0 || t > unique[unique.Count - 1]) unique.Add(t);
            return unique;
        }

        /// <summary>
        /// Çizilen eğrinin noktaları (denetim pikseli). Değerler EnvelopeSpec.Evaluate'ten gelir — motorla aynı fonksiyon.
        /// </summary>
        public PointF[] CurvePoints
        {
            get
            {
                EnvelopeSpec spec = Spec();
                List<double> times = SampleTimes();
                var pts = new PointF[times.Count];
                for (int i = 0; i < pts.Length; i++) pts[i] = ToPixel(times[i], spec.Evaluate(times[i]));
                return pts;
            }
        }

        /// <summary>Piksel y'sini 0…1 değere çevirir (test ve dış kullanım).</summary>
        public double ValueAtPixelY(float y)
        {
            RectangleF r = PlotRect;
            return (r.Bottom - y) / r.Height * _vMax;
        }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            RectangleF plot = PlotRect;
            using (var basePen = new Pen(UiTheme.Border, UiTheme.InputBorderWidth))
                g.DrawLine(basePen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);   // taban çizgisi = efekt yok (0)

            if (TotalMs <= 0) return;

            // Aşmalı eğride 1 seviyesi kesikli çizgi (tepe = kırpma sınırı 1,25): taşan kısım "fazla" olarak görünür
            if (_vMax > 1.0)
            {
                float y1 = ToPixel(0, 1).Y;
                using (var guide = new Pen(UiTheme.MutedText, UiTheme.InputBorderWidth) { DashStyle = DashStyle.Dot })
                    g.DrawLine(guide, plot.Left, y1, plot.Right, y1);
            }

            // Yükseliş / tutma bitişlerinde ince dikey çizgiler
            float attackX = ToPixel(_attackMs, 0).X;
            float holdX = ToPixel(_attackMs + _holdMs, 0).X;
            using (var markPen = new Pen(UiTheme.Border, UiTheme.InputBorderWidth))
            {
                g.DrawLine(markPen, attackX, plot.Top, attackX, plot.Bottom);
                if (_holdMs > 0) g.DrawLine(markPen, holdX, plot.Top, holdX, plot.Bottom);
            }

            // Eğri: altı yarı saydam Accent dolgu, üstü 2 px Accent çizgi
            PointF[] pts = CurvePoints;
            if (pts.Length >= 2)
            {
                var area = new List<PointF>(pts);
                area.Add(new PointF(pts[pts.Length - 1].X, plot.Bottom));
                area.Add(new PointF(pts[0].X, plot.Bottom));
                using (var brush = new SolidBrush(UiTheme.WithOpacity(UiTheme.Accent, UiTheme.EnvelopeFillOpacity)))
                    g.FillPolygon(brush, area.ToArray());
                using (var pen = new Pen(UiTheme.Accent, UiTheme.EnvelopeLineWidth) { LineJoin = LineJoin.Round })
                    g.DrawLines(pen, pts);
            }

            // Süre etiketleri (taban çizgisinin altında): yükseliş sonu, tutma sonu, toplam süre (sağda)
            int labelTop = (int)plot.Bottom + UiTheme.Space1 / 2;
            Rectangle attackLabel = DrawTimeLabel(g, _attackMs, attackX, labelTop, Rectangle.Empty, false);
            Rectangle last = attackLabel;
            if (_holdMs > 0) last = DrawTimeLabel(g, _attackMs + _holdMs, holdX, labelTop, last, false);
            DrawTimeLabel(g, TotalMs, ToPixel(TotalMs, 0).X, labelTop, last, true);

            if (_editable) DrawHandles(g);
        }

        /// <summary>Tutamaklar: Accent daire, kart zemini renginde ince halka (eğri çizgisinin üstünde seçilebilir dursun); üstündeyken büyür.</summary>
        private void DrawHandles(Graphics g)
        {
            Color ring = RoundRect.ParentBack(this);
            Color fill = Enabled ? UiTheme.Accent : UiTheme.WithOpacity(UiTheme.Accent, UiTheme.DisabledOpacity);
            for (int i = AttackHandle; i <= DecayHandle; i++)
            {
                bool hot = i == _hoverHandle || i == _dragHandle;
                float d = UiTheme.EnvelopeHandleSize + (hot ? UiTheme.Space1 : 0);
                PointF c = HandleCenter(i);
                var r = new RectangleF(c.X - d / 2f, c.Y - d / 2f, d, d);
                using (var brush = new SolidBrush(fill)) g.FillEllipse(brush, r);
                using (var pen = new Pen(ring, UiTheme.InputFocusBorderWidth)) g.DrawEllipse(pen, r);
            }
        }

        /// <summary>
        /// "40 ms" etiketini x'in altına ortalar (kenarlardan taşmaz). Önceki etiketle çakışıyorsa çizmez. rightAligned: sağ kenara yaslı.
        /// Çizilen etiketin dikdörtgenini (çizilmediyse önceki) döner.
        /// </summary>
        private Rectangle DrawTimeLabel(Graphics g, int ms, float x, int top, Rectangle previous, bool rightAligned)
        {
            string text = ms.ToString(CultureInfo.InvariantCulture) + " ms";
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            Size size = TextRenderer.MeasureText(g, text, UiTheme.CaptionFont, new Size(int.MaxValue, int.MaxValue), flags);
            int left = rightAligned ? (int)Math.Round(x) - size.Width : (int)Math.Round(x - size.Width / 2f);
            left = Math.Max(0, Math.Min(Width - size.Width, left));
            var rect = new Rectangle(left, top, size.Width, size.Height);
            if (!previous.IsEmpty && rect.Left < previous.Right + UiTheme.Space1) return previous;   // çakışıyor: atla
            TextRenderer.DrawText(g, text, UiTheme.CaptionFont, rect, UiTheme.MutedText, flags);
            return rect;
        }
    }
}
