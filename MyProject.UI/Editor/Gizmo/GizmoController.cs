using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using SkiaSharp;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Önizlemedeki tut-sürükle (G57-B) beyni: seçili öğenin tutamaklarını Engine\Gizmo'dan alır, fare olaylarını sürüklemeye çevirir
    /// ve her adımı EditorSession.ExecuteGesture ile gönderir (bir sürükleme = TEK geri al adımı). İş mantığı Engine'dedir; burada yalnız
    /// seçim, mod, fare durumu ve çizim vardır. PreviewView yalnız fare olaylarını buraya iletir ve Draw'u çağırır.
    /// </summary>
    public sealed class GizmoController
    {
        private EditorSession _session;
        private IEffectSource _effects;
        private Func<long> _playheadMs = () => 0;
        private Func<bool> _isPlaying = () => false;
        private Func<string> _selectedId = () => null;
        private Action<string> _select = id => { };
        private Action<string, bool> _status = (t, e) => { };

        private GizmoDrag _drag;
        private string _gestureId;
        private int _gestureCounter;
        private List<GizmoGuide> _guides = new List<GizmoGuide>();
        private GizmoHandle _hover;
        private PointD _lastPoint;
        private string _signature = "";
        private bool _cameraMode;
        private GizmoMode _mode = GizmoMode.Transform;
        private bool _autoKey;
        private string _maskTarget;       // G70: "Maskeyi tuvalde düzenle" açıkken tutamakları gösterilen EFEKT
        private string _maskSelection;    // G70: o anda zaman çizgisinde seçili olan öğe (seçim değişirse düzenleme kapanır)

        /// <summary>Tutamakların çizimi/durumu değişti: önizleme yeniden çizilsin.</summary>
        public event EventHandler Changed;
        /// <summary>Mod, kamera seçimi ya da Otomatik keyframe değişti (düğmelerin işaretlerini güncellemek için).</summary>
        public event EventHandler StateChanged;

        public void Attach(EditorSession session, IEffectSource effects, Func<long> playheadMs, Func<bool> isPlaying, Func<string> selectedId, Action<string> select, Action<string, bool> status)
        {
            _session = session;
            _effects = effects;
            _playheadMs = playheadMs ?? (() => 0);
            _isPlaying = isPlaying ?? (() => false);
            _selectedId = selectedId ?? (() => null);
            _select = select ?? (id => { });
            _status = status ?? ((t, e) => { });
        }

        // ---------------------------------------------------------------- Durum

        /// <summary>Kamera düzenleniyor (seçim yerine): tutamaklar kamera çerçevesidir.</summary>
        public bool CameraMode
        {
            get { return _cameraMode; }
            set { if (_cameraMode == value) return; _cameraMode = value; if (value) _maskTarget = null; EndDrag(); RaiseState(); }
        }

        /// <summary>Transform / Crop (Kırp) / Mask (Maskeyi tuvalde düzenle). Seçim değişince Transform'a döner.</summary>
        public GizmoMode Mode
        {
            get { return _mode; }
            set
            {
                if (_mode == value) return;
                _mode = value;
                if (value != GizmoMode.Mask) _maskTarget = null;   // G70: Esc / Kırp (C) efekt maskesi düzenlemesini de kapatır
                EndDrag();
                RaiseState();
            }
        }

        /// <summary>
        /// G70: tuvalde maskesi düzenlenen efekt (yoksa null). Efekt bir KLİBE bağlıysa zaman çizgisinde seçili olan klibin kendisidir;
        /// bu yüzden tutamak hedefi seçimden ayrı tutulur.
        /// </summary>
        public string MaskTargetId { get { return _maskTarget; } }

        /// <summary>G70: "Maskeyi tuvalde düzenle" (efekt denetçisi): tutamaklar bu efektin maskesine bağlanır.</summary>
        public void EditMask(string effectId)
        {
            if (effectId == null) return;
            EndDrag();
            _cameraMode = false;
            _maskTarget = effectId;
            _maskSelection = _selectedId();
            _mode = GizmoMode.Mask;
            _signature = "";   // hedef değişti: Tick bunu "başka öğe seçildi" saymasın
            RaiseState();
        }

        /// <summary>G70: efekt maskesi düzenlemesini kapatır (açık değilse bir şey yapmaz).</summary>
        public void EndMaskEdit()
        {
            if (_maskTarget == null) return;
            _maskTarget = null;
            _signature = "";
            Mode = GizmoMode.Transform;
            RaiseState();
        }

        /// <summary>Otomatik keyframe: sürükleme anahtarı olmayan alanlara da anahtar yazar.</summary>
        public bool AutoKeyframe
        {
            get { return _autoKey; }
            set { if (_autoKey == value) return; _autoKey = value; RaiseState(); }
        }

        /// <summary>Etkin hedef: kamera kipinde "camera", değilse zaman çizgisindeki tek seçili öğe.</summary>
        public string TargetId { get { return _cameraMode ? CameraData.Id : (_maskTarget ?? _selectedId()); } }

        public bool IsDragging { get { return _drag != null; } }

        /// <summary>Oynatırken tutamaklar gizlidir.</summary>
        public bool HandlesVisible { get { return _session != null && !_isPlaying() && TargetId != null; } }

        public GizmoContext MakeContext(double canvasPerViewPx)
        {
            CanvasData c = _session.Document.Canvas;
            return new GizmoContext
            {
                Doc = _session.Document, Effects = _effects, CanvasW = c.Width, CanvasH = c.Height, CanvasPerViewPx = canvasPerViewPx,
                Ms = _playheadMs(), Mode = _mode, AutoKeyframe = _autoKey, SnapPx = UiTheme.GizmoSnapPx, KnobOffsetPx = UiTheme.GizmoKnobOffset
            };
        }

        /// <summary>Şu anki tutamak kümesi (yoksa null). Tanı/test için de açık.</summary>
        public GizmoSet CurrentSet(double canvasPerViewPx)
        {
            if (_session == null) return null;
            string id = TargetId;
            if (id == null) return null;
            GizmoContext ctx = MakeContext(canvasPerViewPx);
            GizmoSet set = GizmoGeometry.For(ctx, id);
            if (set != null)
            {
                // Klip bütün tuvali kaplayınca döndürme topuzu önizlemenin üst kenarında yarım kalıyordu: hep tuvalin içinde, bütün görünür
                double m = (UiTheme.GizmoKnobRadius + UiTheme.Space1) * canvasPerViewPx;
                foreach (GizmoHandle h in set.Handles)
                    if (h.Kind == HandleKind.Rotate || h.Kind == HandleKind.CameraRotate)
                        h.Position = new PointD(Math.Max(m, Math.Min(ctx.CanvasW - m, h.Position.X)), Math.Max(m, Math.Min(ctx.CanvasH - m, h.Position.Y)));
            }
            if (set != null && id == _maskTarget)   // G70: maske kipinde efektin kendi tutamakları (nokta/yarıçap) araya girmesin
                set.Handles.RemoveAll(h => h.Kind != HandleKind.MaskMove && h.Kind != HandleKind.MaskCorner && h.Kind != HandleKind.MaskFeather);
            return set;
        }

        /// <summary>Düğme/zaman değişimlerini yoklar (EditorForm zamanlayıcısı): çizimi etkileyen bir şey değiştiyse Changed.</summary>
        public void Tick()
        {
            if (_session == null) return;
            if (_maskTarget != null)
            {
                // G70: başka öğe seçildi, efekt ya da maskesi gitti (silme, geri al): düzenleme kapanır
                EffectItem fx = _session.Document.FindItem(_maskTarget);
                if (_selectedId() != _maskSelection || fx == null || fx.Mask == null) EndMaskEdit();
            }
            string sig = _session.Revision + "|" + _playheadMs() + "|" + TargetId + "|" + _mode + "|" + _isPlaying() + "|" + _cameraMode;
            if (sig == _signature) return;
            if (_signature != "" && _selectionOf(_signature) != TargetId && _mode != GizmoMode.Transform && !_cameraMode)
            {
                _mode = GizmoMode.Transform;   // başka öğe seçilince kırp/maske kipi kalkar
                RaiseState();
                sig = _session.Revision + "|" + _playheadMs() + "|" + TargetId + "|" + _mode + "|" + _isPlaying() + "|" + _cameraMode;
            }
            _signature = sig;
            RaiseChanged();
        }

        private static string _selectionOf(string sig)
        {
            string[] p = sig.Split('|');
            return p.Length > 2 && p[2].Length > 0 ? p[2] : null;
        }

        private void RaiseChanged() { var h = Changed; if (h != null) h(this, EventArgs.Empty); }
        private void RaiseState() { var h = StateChanged; if (h != null) h(this, EventArgs.Empty); RaiseChanged(); }

        // ---------------------------------------------------------------- Fare

        /// <summary>Fare basıldı (nokta = TUVAL pikseli). İşlendiyse true. scale = tuval pikseli / görünüm pikseli.</summary>
        public bool MouseDown(PointD canvasPoint, GizmoModifiers mods, double scale)
        {
            if (_session == null) return false;
            _lastPoint = canvasPoint;
            // 1) tutamak / gövde (oynatırken yok)
            GizmoSet set = HandlesVisible ? CurrentSet(scale) : null;
            if (set != null)
            {
                GizmoHandle hit = set.HitTest(canvasPoint, scale);
                if (hit != null) { BeginDrag(set, hit, canvasPoint, scale); return true; }
            }
            if (_cameraMode) return false;
            if (_maskTarget != null) return true;   // G70: maske düzenlenirken boşa tıklamak seçimi / klibi oynatmaz
            // 2) tıkla = seç: en üst katman; Alt+tık = bir alttaki
            GizmoContext ctx = MakeContext(scale);
            List<string> hits = GizmoGeometry.PickAll(ctx, canvasPoint);
            if (hits.Count == 0) return false;
            string current = _selectedId();
            int idx = current == null ? -1 : hits.IndexOf(current);
            string pick = (mods & GizmoModifiers.Alt) != 0 && idx >= 0 ? hits[(idx + 1) % hits.Count] : (idx >= 0 && (mods & GizmoModifiers.Alt) == 0 ? current : hits[0]);
            if (pick != current) _select(pick);
            if (_isPlaying()) return true;
            // seçilir seçilmez aynı basışla taşıma başlasın (basılı tutup sürükle)
            GizmoSet picked = GizmoGeometry.For(MakeContext(scale), pick);
            GizmoHandle body = picked == null ? null : picked.Handles.FirstOrDefault(h => h.Kind == HandleKind.Move);
            if (body != null) BeginDrag(picked, body, canvasPoint, scale);
            RaiseChanged();
            return true;
        }

        private void BeginDrag(GizmoSet set, GizmoHandle handle, PointD point, double scale)
        {
            _drag = GizmoDrag.Begin(MakeContext(scale), set, handle, point);
            _gestureId = "mouse-" + (++_gestureCounter).ToString(CultureInfo.InvariantCulture);
            _guides = new List<GizmoGuide>();
        }

        /// <summary>Fare oynadı. Dönüş: imlecin alacağı biçim. Sürükleme sürüyorsa komut gönderir.</summary>
        public GizmoCursor MouseMove(PointD canvasPoint, GizmoModifiers mods, double scale, bool leftDown)
        {
            if (_session == null) return GizmoCursor.Default;
            _lastPoint = canvasPoint;
            if (_drag != null)
            {
                if (!leftDown) { EndDrag(); return GizmoCursor.Default; }
                GizmoEdit edit = _drag.Update(_session.Document, canvasPoint, mods);
                if (edit.Commands.Count > 0)
                {
                    CommandResult r = _session.ExecuteGesture(_gestureId, edit.Commands);
                    if (!r.Ok)
                    {
                        _status(EffectListView.ErrorText(r), true);   // örn. TRACK_LOCKED
                        EndDrag();
                        return GizmoCursor.Default;
                    }
                    if (edit.SummaryText != null) _status(EngineText.Of(edit.SummaryText), false);
                }
                _guides = edit.Guides;
                RaiseChanged();
                return _drag.Handle.Cursor;
            }
            GizmoHandle h = null;
            if (HandlesVisible)
            {
                GizmoSet set = CurrentSet(scale);
                if (set != null) h = set.HitTest(canvasPoint, scale);
            }
            if (!ReferenceEquals(h, _hover)) { _hover = h; RaiseChanged(); }
            return h != null ? h.Cursor : GizmoCursor.Default;
        }

        public void MouseUp()
        {
            EndDrag();
        }

        private void EndDrag()
        {
            if (_drag == null) return;
            _drag = null;
            _gestureId = null;
            _guides = new List<GizmoGuide>();
            RaiseChanged();
        }

        // ---------------------------------------------------------------- Klavye

        /// <summary>
        /// Oklar: seçili klibi/yazıyı 1 px (Shift 10 px) kaydırır. Tek tuş vuruşu tek geri al adımı (her vuruş ayrı hareket kimliği).
        /// İşlendiyse true. Yalnız önizlemeye odaklanmışken, oynatma durmuşken ve tutamaklı bir öğe seçiliyken.
        /// </summary>
        public bool Nudge(Keys keyData)
        {
            if (_session == null || _isPlaying() || _cameraMode || _maskTarget != null) return false;
            Keys code = keyData & Keys.KeyCode;
            Keys mods = keyData & Keys.Modifiers;
            if (mods != Keys.None && mods != Keys.Shift) return false;
            int dx = code == Keys.Left ? -1 : code == Keys.Right ? 1 : 0, dy = code == Keys.Up ? -1 : code == Keys.Down ? 1 : 0;
            if (dx == 0 && dy == 0) return false;
            string id = _selectedId();
            if (id == null) return false;
            ProjectDocument doc = _session.Document;
            GizmoContext ctx = MakeContext(1.0);
            GizmoSet set = GizmoGeometry.For(ctx, id);
            if (set == null || (set.Target != GizmoTarget.Clip && set.Target != GizmoTarget.Text)) return false;
            int step = mods == Keys.Shift ? 10 : 1;
            GizmoHandle body = set.Handles.First(h => h.Kind == HandleKind.Move);
            PointD start = new PointD((body.Polygon[0].X + body.Polygon[2].X) / 2, (body.Polygon[0].Y + body.Polygon[2].Y) / 2);
            GizmoDrag drag = GizmoDrag.Begin(ctx, set, body, start);
            // kamera yokken ekran = tuval; kameralı sahnede 1 px ekran kayması tuvalde 1/zoom px olur (ekranda 1 px görünen kayma)
            GizmoEdit edit = drag.Update(doc, new PointD(start.X + dx * step, start.Y + dy * step), GizmoModifiers.Alt);
            if (edit.Commands.Count == 0) return true;
            CommandResult r = _session.ExecuteGesture("nudge-" + (++_gestureCounter).ToString(CultureInfo.InvariantCulture), edit.Commands);
            if (!r.Ok) _status(EffectListView.ErrorText(r), true);
            return true;
        }

        // ---------------------------------------------------------------- Çizim

        /// <summary>
        /// Tutamakları çizer. imageRect: önizleme görüntüsünün yüzeydeki dikdörtgeni (piksel). Çizim PaintSurface içindedir (GL'de de görünür).
        /// Yalnız UiTheme belirteçleri. Kilitli iz: gri. Maske/efekt çerçevesi: uyarı rengi, kesikli.
        /// </summary>
        public void Draw(SKCanvas canvas, SKRect imageRect)
        {
            if (_session == null || !HandlesVisible || imageRect.Width < 2) return;
            double scale = _session.Document.Canvas.Width / (double)imageRect.Width;   // tuval px / görünüm px
            GizmoSet set = CurrentSet(scale);
            if (set == null) return;
            double k = 1.0 / scale;
            Func<PointD, SKPoint> view = p => new SKPoint((float)(imageRect.Left + p.X * k), (float)(imageRect.Top + p.Y * k));

            SKColor line = ToSk(set.Locked ? UiTheme.GizmoLocked : UiTheme.GizmoLine);
            SKColor maskColor = ToSk(set.Locked ? UiTheme.GizmoLocked : UiTheme.GizmoMask);
            canvas.Save();
            using (var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = UiTheme.GizmoLineWidth, Color = line })
            using (var dash = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = UiTheme.GizmoLineWidth, Color = maskColor, PathEffect = SKPathEffect.CreateDash(new[] { 6f, 4f }, 0) })
            using (var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = ToSk(UiTheme.GizmoHandleFill) })
            {
                foreach (GizmoOutline o in set.Outlines)
                {
                    using (var path = new SKPath())
                    {
                        for (int i = 0; i < o.Points.Length; i++)
                        {
                            SKPoint p = view(o.Points[i]);
                            if (i == 0) path.MoveTo(p); else path.LineTo(p);
                        }
                        if (o.Closed) path.Close();
                        canvas.DrawPath(path, o.Kind == OutlineKind.Box || o.Kind == OutlineKind.CameraFrame ? stroke : dash);
                    }
                }
                // kapalı (kilitli) setin tutamakları yine çizilir ama gri
                float half = UiTheme.GizmoHandleSize / 2f;
                foreach (GizmoHandle h in set.Handles)
                {
                    if (h.IsBody) continue;
                    SKPoint p = view(h.Position);
                    bool hot = ReferenceEquals(h, _hover) || (_drag != null && ReferenceEquals(_drag.Handle, h));
                    bool maskHandle = h.Kind == HandleKind.MaskCorner || h.Kind == HandleKind.MaskFeather;
                    stroke.Color = hot ? ToSk(UiTheme.AccentHover) : (maskHandle && !set.Locked ? maskColor : line);
                    if (h.Kind == HandleKind.Rotate || h.Kind == HandleKind.CameraRotate)
                    {
                        // topuzu kutuya ince bir çizgiyle bağla
                        SKPoint anchor = view(NearestOutlinePoint(set, h.Position));
                        canvas.DrawLine(anchor, p, stroke);
                    }
                    if (h.Round) { canvas.DrawCircle(p, UiTheme.GizmoKnobRadius, fill); canvas.DrawCircle(p, UiTheme.GizmoKnobRadius, stroke); }
                    else
                    {
                        var r = new SKRect(p.X - half, p.Y - half, p.X + half, p.Y + half);
                        canvas.DrawRect(r, fill);
                        canvas.DrawRect(r, stroke);
                    }
                }
                // yapışma kılavuzları (vurgu renginde)
                stroke.Color = ToSk(UiTheme.GizmoGuide);
                foreach (GizmoGuide g in _guides) canvas.DrawLine(view(g.A), view(g.B), stroke);
            }
            canvas.Restore();
        }

        private static PointD NearestOutlinePoint(GizmoSet set, PointD from)
        {
            PointD best = from;
            double bestD = double.MaxValue;
            foreach (GizmoOutline o in set.Outlines.Where(x => x.Kind == OutlineKind.Box || x.Kind == OutlineKind.CameraFrame))
                for (int i = 0; i < o.Points.Length; i++)
                {
                    PointD a = o.Points[i], b = o.Points[(i + 1) % o.Points.Length];
                    PointD ab = b - a;
                    double len2 = PointD.Dot(ab, ab);
                    double t = len2 < 1e-9 ? 0 : Math.Max(0, Math.Min(1, PointD.Dot(from - a, ab) / len2));
                    PointD q = a + ab * t;
                    double d = (q - from).Length;
                    if (d < bestD) { bestD = d; best = q; }
                }
            return best;
        }

        private static SKColor ToSk(System.Drawing.Color c)
        {
            return new SKColor(c.R, c.G, c.B, c.A);
        }

        /// <summary>İmleç biçimi → WinForms imleci.</summary>
        public static Cursor CursorOf(GizmoCursor c)
        {
            switch (c)
            {
                case GizmoCursor.Move: return Cursors.SizeAll;
                case GizmoCursor.SizeNWSE: return Cursors.SizeNWSE;
                case GizmoCursor.SizeNESW: return Cursors.SizeNESW;
                case GizmoCursor.SizeNS: return Cursors.SizeNS;
                case GizmoCursor.SizeWE: return Cursors.SizeWE;
                case GizmoCursor.Rotate: return Cursors.Cross;
                case GizmoCursor.Hand: return Cursors.Hand;
                default: return Cursors.Default;
            }
        }
    }
}
