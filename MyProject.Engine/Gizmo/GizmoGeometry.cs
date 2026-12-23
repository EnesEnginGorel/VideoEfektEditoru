using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine.Render;

namespace MyProject.Engine.Gizmo
{
    /// <summary>
    /// Seçili öğenin tuvaldeki tutamaklarını hesaplar (saf: belge + tuval + an → GizmoSet). Klip / foto / yazı kutusu (dönüşüm, kırpma, ayna ve KAMERA dahil,
    /// keyframe'li değerler o andaki yerel zamanda), klibin maskesi, kamera çerçevesi ve efektin `handles` listesi.
    /// Sürükleme: GizmoDrag. Tıklayınca seçme: <see cref="Pick"/>.
    /// </summary>
    public static class GizmoGeometry
    {
        public const double RotateStepDeg = 15.0;

        /// <summary>
        /// itemId: klip (cl_), yazı (tx_), efekt (fx_) ya da "camera". Öğe yoksa, o anda görünmüyorsa (gizli iz, zaman dışı) null.
        /// </summary>
        public static GizmoSet For(GizmoContext ctx, string itemId)
        {
            if (ctx == null || ctx.Doc == null || itemId == null) return null;
            ProjectDocument doc = ctx.Doc;
            if (itemId == CameraData.Id) return ForCamera(ctx);

            Track track;
            ClipItem clip = doc.FindClip(itemId, out track);
            if (clip != null) return track.Hidden ? null : ForClip(ctx, clip, track);
            TextItem text = doc.FindText(itemId, out track);
            if (text != null) return track.Hidden ? null : ForText(ctx, text, track);
            EffectItem fx = doc.FindItem(itemId);
            if (fx != null) return ForEffect(ctx, fx);
            return null;
        }

        // ---------------------------------------------------------------- kutular

        internal static CameraMap CameraAt(GizmoContext ctx)
        {
            return new CameraMap(ctx.Doc, ctx.CanvasW, ctx.CanvasH, ctx.Ms);
        }

        /// <summary>Klibin o andaki kutusu; ses klibi / medya boyutu bilinmiyorsa null. localMs: klibin yerel zamanı.</summary>
        internal static BoxFrame ClipFrame(GizmoContext ctx, ClipItem clip, CameraMap cam, out long local)
        {
            local = Math.Max(0, ctx.Ms - clip.StartMs);
            TransformData tr = clip.Transform;
            if (tr == null) return null;
            double width = ctx.CanvasW, height = ctx.CanvasH;   // G59: üretici klip tuval boyutunda çizilir (medyası yok)
            if (clip.Generator == null)
            {
                MediaRef media = ctx.Doc.FindMedia(clip.Media);
                if (media == null || media.Kind == MediaRef.AudioKind || media.Width < 1 || media.Height < 1) return null;
                width = media.Width; height = media.Height;
            }
            double fit = Math.Min(ctx.CanvasW / width, ctx.CanvasH / height);
            double scale = V(clip, "transform.scale", tr.Scale, local), rot = V(clip, "transform.rotationDeg", tr.RotationDeg, local);
            double ox, oy;
            tr.CenterOffset(width * fit, height * fit, scale, rot, out ox, out oy);
            return new BoxFrame(
                V(clip, "transform.x", tr.X, local) * ctx.CanvasW + ox, V(clip, "transform.y", tr.Y, local) * ctx.CanvasH + oy,
                width * fit * scale, height * fit * scale,
                rot, tr.FlipH, tr.FlipV, cam);
        }

        internal static BoxFrame TextFrame(GizmoContext ctx, TextItem text, CameraMap cam, out long local)
        {
            local = Math.Max(0, ctx.Ms - text.StartMs);
            double bw, bh;
            if (!TextProbe.BlockSizeAtUnitScale(text, ctx.CanvasW, ctx.CanvasH, out bw, out bh))
            {
                // yazı boş / stili geçersiz: yine de tutulabilsin diye küçük bir kutu
                bw = ctx.CanvasW * 0.2; bh = ctx.CanvasH * 0.08;
            }
            TransformData tr = text.Transform;
            double scale = V(text, "transform.scale", tr.Scale, local);
            return new BoxFrame(
                V(text, "transform.x", tr.X, local) * ctx.CanvasW, V(text, "transform.y", tr.Y, local) * ctx.CanvasH,
                bw * scale, bh * scale, V(text, "transform.rotationDeg", tr.RotationDeg, local), false, false, cam);
        }

        internal static void CropAt(ClipItem clip, long local, out double l, out double t, out double r, out double b)
        {
            CropData c = clip.Transform != null ? clip.Transform.Crop : null;
            if (c == null) { l = t = r = b = 0; return; }
            l = V(clip, "transform.crop.l", c.L, local); t = V(clip, "transform.crop.t", c.T, local);
            r = V(clip, "transform.crop.r", c.R, local); b = V(clip, "transform.crop.b", c.B, local);
        }

        internal static double V(IAnimatable owner, string path, double baseValue, long local)
        {
            List<Keyframe> keys;
            return owner.Animations.TryGetValue(path, out keys) && keys.Count > 0 ? Animatable.Evaluate(baseValue, keys, local) : baseValue;
        }

        // ---------------------------------------------------------------- klip

        private static GizmoSet ForClip(GizmoContext ctx, ClipItem clip, Track track)
        {
            long local;
            CameraMap cam = CameraAt(ctx);
            BoxFrame f = ClipFrame(ctx, clip, cam, out local);
            if (f == null) return null;
            if (ctx.Ms < clip.StartMs || ctx.Ms >= Timeline.ClipEndMs(clip)) return null;

            var set = new GizmoSet { ItemId = clip.Id, Target = GizmoTarget.Clip, Mode = ctx.Mode, Locked = track.Locked, Title = clip.Id };
            double l, t, r, b;
            CropAt(clip, local, out l, out t, out r, out b);
            r = 1 - r; b = 1 - b;
            PointD[] corners = f.ScreenCorners(l, t, r, b);
            set.Outlines.Add(new GizmoOutline { Kind = OutlineKind.Box, Points = corners });

            if (clip.Mask != null) AddMask(ctx, set, clip, clip.Mask, f, local, ctx.Mode == GizmoMode.Mask);
            if (ctx.Mode == GizmoMode.Mask && clip.Mask != null) return set;   // maske kipinde klip tutamakları yok

            set.Handles.Add(new GizmoHandle { Kind = HandleKind.Move, LabelText = Msg.T("engine.gizmo.move", "Taşı"), Polygon = corners, Cursor = GizmoCursor.Move });
            if (ctx.Mode == GizmoMode.Crop)
            {
                // kenar tutamakları (kaynak koordinatında sol/üst/sağ/alt)
                PointD[] mids =
                {
                    f.ToScreen(l, (t + b) / 2), f.ToScreen((l + r) / 2, t), f.ToScreen(r, (t + b) / 2), f.ToScreen((l + r) / 2, b)
                };
                for (int i = 0; i < 4; i++)
                    set.Handles.Add(new GizmoHandle { Kind = HandleKind.CropEdge, Index = i, LabelText = Msg.T("engine.gizmo.crop", "Kırp"), Position = mids[i], Cursor = EdgeCursor(mids[i], corners), HitRadiusPx = 9 });
                return set;
            }
            AddTransformHandles(ctx, set, f, corners);
            return set;
        }

        private static GizmoSet ForText(GizmoContext ctx, TextItem text, Track track)
        {
            if (ctx.Ms < text.StartMs || ctx.Ms >= text.StartMs + text.DurationMs) return null;
            long local;
            BoxFrame f = TextFrame(ctx, text, CameraAt(ctx), out local);
            var set = new GizmoSet { ItemId = text.Id, Target = GizmoTarget.Text, Mode = GizmoMode.Transform, Locked = track.Locked, Title = text.Id };
            PointD[] corners = f.ScreenCorners(0, 0, 1, 1);
            set.Outlines.Add(new GizmoOutline { Kind = OutlineKind.Box, Points = corners });
            set.Handles.Add(new GizmoHandle { Kind = HandleKind.Move, LabelText = Msg.T("engine.gizmo.move", "Taşı"), Polygon = corners, Cursor = GizmoCursor.Move });
            AddTransformHandles(ctx, set, f, corners);
            return set;
        }

        private static void AddTransformHandles(GizmoContext ctx, GizmoSet set, BoxFrame f, PointD[] corners)
        {
            PointD center = f.Cam.Forward(f.Center);
            for (int i = 0; i < 4; i++)
                set.Handles.Add(new GizmoHandle
                {
                    Kind = HandleKind.ScaleCorner, Index = i, LabelText = Msg.T("engine.gizmo.scale", "Ölçekle"), Position = corners[i], HitRadiusPx = 9,
                    Cursor = ((corners[i].X - center.X) * (corners[i].Y - center.Y) >= 0) ? GizmoCursor.SizeNWSE : GizmoCursor.SizeNESW
                });
            // döndürme topuzu: kutunun "yukarı" yönünde, en üst noktanın biraz ötesinde (kamera dönmesi dahil)
            PointD up = f.Cam.ForwardDirection(new PointD(Math.Sin(f.RotDeg * Math.PI / 180.0), -Math.Cos(f.RotDeg * Math.PI / 180.0)));
            double ul = up.Length;
            up = ul < 1e-9 ? new PointD(0, -1) : up * (1.0 / ul);
            double reach = 0;
            foreach (PointD c in corners) reach = Math.Max(reach, PointD.Dot(c - center, up));
            set.Handles.Add(new GizmoHandle
            {
                Kind = HandleKind.Rotate, LabelText = Msg.T("engine.gizmo.rotate", "Döndür"), Position = KeepNear(ctx, center + up * (reach + ctx.KnobOffsetPx * ctx.CanvasPerViewPx)),
                Cursor = GizmoCursor.Rotate, HitRadiusPx = 10, Round = true
            });
        }

        /// <summary>Topuz tuvalin çok dışına düşmesin (kutu tuvali kaplıyorsa görünür kalsın): tuval çerçevesinin 8 görünüm pikseli ötesine sıkıştırılır.</summary>
        private static PointD KeepNear(GizmoContext ctx, PointD p)
        {
            double m = 8 * ctx.CanvasPerViewPx;
            return new PointD(Math.Max(-m, Math.Min(ctx.CanvasW + m, p.X)), Math.Max(-m, Math.Min(ctx.CanvasH + m, p.Y)));
        }

        private static GizmoCursor EdgeCursor(PointD mid, PointD[] corners)
        {
            PointD c = new PointD((corners[0].X + corners[2].X) / 2, (corners[0].Y + corners[2].Y) / 2);
            PointD d = mid - c;
            return Math.Abs(d.X) >= Math.Abs(d.Y) ? GizmoCursor.SizeWE : GizmoCursor.SizeNS;
        }

        // ---------------------------------------------------------------- maske

        private static void AddMask(GizmoContext ctx, GizmoSet set, IAnimatable owner, MaskData m, BoxFrame space, long local, bool handles)
        {
            double x = V(owner, "mask.x", m.X, local), y = V(owner, "mask.y", m.Y, local);
            double w = V(owner, "mask.w", m.W, local), h = V(owner, "mask.h", m.H, local);
            double feather = V(owner, "mask.feather", m.Feather, local);
            double l = x - w / 2, r = x + w / 2, t = y - h / 2, b = y + h / 2;

            PointD[] outline;
            if (m.Shape == "ellipse")
            {
                outline = new PointD[48];
                for (int i = 0; i < outline.Length; i++)
                {
                    double a = 2 * Math.PI * i / outline.Length;
                    outline[i] = space.ToScreen(x + Math.Cos(a) * w / 2, y + Math.Sin(a) * h / 2);
                }
            }
            else outline = space.ScreenCorners(l, t, r, b);
            set.Outlines.Add(new GizmoOutline { Kind = OutlineKind.Mask, Points = outline });
            if (!handles) return;

            PointD[] corners = space.ScreenCorners(l, t, r, b);
            set.Handles.Add(new GizmoHandle { Kind = HandleKind.MaskMove, LabelText = Msg.T("engine.gizmo.moveMask", "Maskeyi taşı"), Polygon = m.Shape == "ellipse" ? outline : corners, Cursor = GizmoCursor.Move });
            PointD center = space.ToScreen(x, y);
            for (int i = 0; i < 4; i++)
                set.Handles.Add(new GizmoHandle
                {
                    Kind = HandleKind.MaskCorner, Index = i, LabelText = Msg.T("engine.gizmo.sizeMask", "Maskeyi boyutlandır"), Position = corners[i], HitRadiusPx = 9,
                    Cursor = ((corners[i].X - center.X) * (corners[i].Y - center.Y) >= 0) ? GizmoCursor.SizeNWSE : GizmoCursor.SizeNESW
                });
            // yumuşaklık topuzu: sağ kenarın ortasından dışarı feather kadar (kutu yüksekliği biriminde)
            double fu = feather * space.H / Math.Max(1e-9, space.W);
            set.Handles.Add(new GizmoHandle
            {
                Kind = HandleKind.MaskFeather, LabelText = Msg.T("engine.gizmo.feather", "Yumuşaklık"), Position = space.ToScreen(r + fu, y), Cursor = GizmoCursor.SizeWE, Round = true, HitRadiusPx = 9
            });
        }

        // ---------------------------------------------------------------- kamera

        /// <summary>
        /// Kamera çerçevesi EKRAN uzayındadır (kamera zaten sahneyi hareket ettirir; "görünen bölge" ekranın kendisidir): ekranın içine çekilmiş bir çerçeve.
        /// Gövdeyi sürüklemek sahneyi parmakla iter gibi kaydırır (x,y), köşe = zoom, topuz = dönme.
        /// </summary>
        private static GizmoSet ForCamera(GizmoContext ctx)
        {
            var set = new GizmoSet { ItemId = CameraData.Id, Target = GizmoTarget.Camera, Mode = GizmoMode.Transform, Title = "Kamera" };
            double w = ctx.CanvasW, h = ctx.CanvasH, inset = 0.1;
            PointD[] c = { new PointD(w * inset, h * inset), new PointD(w * (1 - inset), h * inset), new PointD(w * (1 - inset), h * (1 - inset)), new PointD(w * inset, h * (1 - inset)) };
            set.Outlines.Add(new GizmoOutline { Kind = OutlineKind.CameraFrame, Points = c });
            set.Handles.Add(new GizmoHandle { Kind = HandleKind.CameraPan, LabelText = Msg.T("engine.gizmo.panCamera", "Kamerayı kaydır"), Polygon = c, Cursor = GizmoCursor.Move });
            for (int i = 0; i < 4; i++)
                set.Handles.Add(new GizmoHandle { Kind = HandleKind.CameraZoom, Index = i, LabelText = Msg.T("engine.gizmo.zoomCamera", "Yakınlaştır"), Position = c[i], HitRadiusPx = 9, Cursor = i % 2 == 0 ? GizmoCursor.SizeNWSE : GizmoCursor.SizeNESW });
            set.Handles.Add(new GizmoHandle
            {
                Kind = HandleKind.CameraRotate, LabelText = Msg.T("engine.gizmo.rotateCamera", "Kamerayı döndür"), Position = new PointD(w / 2, h * inset - ctx.KnobOffsetPx * ctx.CanvasPerViewPx),
                Cursor = GizmoCursor.Rotate, Round = true, HitRadiusPx = 10
            });
            return set;
        }

        // ---------------------------------------------------------------- efekt

        /// <summary>Efektin çalıştığı alan: effects izindeki efekt = tuval; klibin kendi efekti (G59: ya da üretici öğesi) = klibin kutusu. (Maske ve `handles` bu alanda tanımlıdır.)</summary>
        internal static BoxFrame EffectSpace(GizmoContext ctx, EffectItem fx, CameraMap cam, out long local, out ClipItem owningClip)
        {
            owningClip = null;
            foreach (Track t in ctx.Doc.Tracks)
                foreach (ClipItem c in t.Clips)
                    if (c.Generator == fx || c.Effects != null && c.Effects.Contains(fx)) owningClip = c;
            local = Math.Max(0, ctx.Ms - ctx.Doc.OriginOf(fx));
            if (owningClip == null) return new BoxFrame(ctx.CanvasW / 2.0, ctx.CanvasH / 2.0, ctx.CanvasW, ctx.CanvasH, 0, false, false, cam);
            long clipLocal;
            return ClipFrame(ctx, owningClip, cam, out clipLocal);
        }

        private static GizmoSet ForEffect(GizmoContext ctx, EffectItem fx)
        {
            long local;
            ClipItem owning;
            CameraMap cam = CameraAt(ctx);
            BoxFrame space = EffectSpace(ctx, fx, cam, out local, out owning);
            if (space == null) return null;
            if (owning != null)
            {
                Track ot;
                ctx.Doc.FindClip(owning.Id, out ot);
                if (ot != null && ot.Hidden) return null;
            }
            Track fxTrack = ctx.Doc.Tracks.FirstOrDefault(t => t.Items.Contains(fx) || t.Clips.Any(c => c.Generator == fx || c.Effects != null && c.Effects.Contains(fx)));
            if (fxTrack != null && fxTrack.Hidden) return null;

            var set = new GizmoSet { ItemId = fx.Id, Target = GizmoTarget.Effect, Mode = GizmoMode.Transform, Locked = fxTrack != null && fxTrack.Locked, Title = fx.Id };
            EffectDescriptor d = ctx.Effects != null ? ctx.Effects.Resolve(fx.Effect) : null;
            if (d != null)
            {
                for (int i = 0; i < d.Handles.Count; i++)
                    AddEffectHandle(ctx, set, fx, d, d.Handles[i], i, space, local);
            }
            if (fx.Mask != null) AddMask(ctx, set, fx, fx.Mask, space, local, true);
            return set;
        }

        /// <summary>Efekt parametresinin o andaki değeri (anahtar varsa anahtardan, yoksa öğedeki sayı, yoksa tanımdaki varsayılan).</summary>
        internal static double ParamValue(EffectItem fx, EffectDescriptor d, string name, long local)
        {
            EffectParam p = d.Params.FirstOrDefault(x => x.Name == name);
            double baseValue = p != null ? p.Default : 0;
            Newtonsoft.Json.Linq.JToken t = fx.Params != null ? fx.Params[name] : null;
            if (t != null && (t.Type == Newtonsoft.Json.Linq.JTokenType.Integer || t.Type == Newtonsoft.Json.Linq.JTokenType.Float)) baseValue = Suggest.ToDouble(t);
            return V(fx, "params." + name, baseValue, local);
        }

        /// <summary>1 birim parametre değerinin kutu pikselindeki uzunluğu: `@unit px` ise kutu yüksekliği/1080 (1080p referanslı), yoksa kısa kenar.</summary>
        internal static double RadiusUnit(EffectDescriptor d, string param, BoxFrame space)
        {
            EffectParam p = d.Params.FirstOrDefault(x => x.Name == param);
            return p != null && p.Unit == "px" ? space.H / 1080.0 : Math.Min(space.W, space.H);
        }

        /// <summary>Radyal tutamak kolunun uzunluğu (kutu pikseli): açı tutamağı hep aynı uzunlukta bir kol çizer.</summary>
        internal static double AngleArm(BoxFrame space)
        {
            return Math.Min(space.W, space.H) * 0.18;
        }

        private static void AddEffectHandle(GizmoContext ctx, GizmoSet set, EffectItem fx, EffectDescriptor d, EffectHandle h, int index, BoxFrame space, long local)
        {
            string label = h.Label ?? h.Kind;
            if (h.Kind == EffectHandle.Point)
            {
                double u = ParamValue(fx, d, h.X, local), v = ParamValue(fx, d, h.Y, local);
                set.Handles.Add(new GizmoHandle { Kind = HandleKind.EffectPoint, Index = index, Label = label, Position = space.ToScreen(u, v), Cursor = GizmoCursor.Move, Round = true, HitRadiusPx = 11 });
                return;
            }
            double cu = ParamValue(fx, d, h.OfX, local), cv = ParamValue(fx, d, h.OfY, local);
            double value = ParamValue(fx, d, h.Param, local);
            if (h.Kind == EffectHandle.Radius)
            {
                double rpx = value * RadiusUnit(d, h.Param, space);
                // kutu yerel pikselinde sağa doğru: (cu·W + r, cv·H)
                set.Handles.Add(new GizmoHandle
                {
                    Kind = HandleKind.EffectRadius, Index = index, Label = label,
                    Position = space.ToScreen(cu + rpx / space.W, cv), Cursor = GizmoCursor.SizeWE, Round = true, HitRadiusPx = 10
                });
                // halkayı da çiz (çember)
                var ring = new PointD[48];
                for (int i = 0; i < ring.Length; i++)
                {
                    double a = 2 * Math.PI * i / ring.Length;
                    ring[i] = space.ToScreen(cu + Math.Cos(a) * rpx / space.W, cv + Math.Sin(a) * rpx / space.H);
                }
                set.Outlines.Add(new GizmoOutline { Kind = OutlineKind.Mask, Points = ring });
            }
            else
            {
                double arm = AngleArm(space);
                double a = value * Math.PI / 180.0;
                set.Handles.Add(new GizmoHandle
                {
                    Kind = HandleKind.EffectAngle, Index = index, Label = label,
                    Position = space.ToScreen(cu + Math.Cos(a) * arm / space.W, cv + Math.Sin(a) * arm / space.H), Cursor = GizmoCursor.Rotate, Round = true, HitRadiusPx = 10
                });
                set.Outlines.Add(new GizmoOutline { Kind = OutlineKind.Mask, Closed = false, Points = new[] { space.ToScreen(cu, cv), space.ToScreen(cu + Math.Cos(a) * arm / space.W, cv + Math.Sin(a) * arm / space.H) } });
            }
        }

        // ---------------------------------------------------------------- seçme

        /// <summary>
        /// Önizlemede (ekran noktası) tıklanan görünür katmanlar, EN ÜSTTEN aşağıya: klip / foto / yazı, döndürülmüş + aynalı + kırpılmış + kameralı kutuya göre.
        /// Gizli iz atlanır; ses klibi katman değildir. Alt+tık için sıradaki aday (skip).
        /// </summary>
        public static List<string> PickAll(GizmoContext ctx, PointD screenPoint)
        {
            var hits = new List<string>();
            ProjectDocument doc = ctx.Doc;
            CameraMap cam = CameraAt(ctx);
            for (int ti = doc.Tracks.Count - 1; ti >= 0; ti--)
            {
                Track track = doc.Tracks[ti];
                if (track.Hidden) continue;
                if (track.Kind == ProjectDocument.TextKind)
                {
                    foreach (TextItem x in track.Texts)
                    {
                        if (ctx.Ms < x.StartMs || ctx.Ms >= x.StartMs + x.DurationMs) continue;
                        long local;
                        BoxFrame f = TextFrame(ctx, x, cam, out local);
                        if (Inside(f, 0, 0, 1, 1, screenPoint)) hits.Add(x.Id);
                    }
                }
                else if (track.Kind == ProjectDocument.VideoKind)
                {
                    foreach (ClipItem c in track.Clips)
                    {
                        if (ctx.Ms < c.StartMs || ctx.Ms >= Timeline.ClipEndMs(c)) continue;
                        long local;
                        BoxFrame f = ClipFrame(ctx, c, cam, out local);
                        if (f == null) continue;
                        double l, t, r, b;
                        CropAt(c, local, out l, out t, out r, out b);
                        if (Inside(f, l, t, 1 - r, 1 - b, screenPoint)) hits.Add(c.Id);
                    }
                }
            }
            return hits;
        }

        /// <summary>skip=0 en üstteki; Alt+tık her seferinde bir altındakini seçmek için skip artırır. Katman yoksa null.</summary>
        public static string Pick(GizmoContext ctx, PointD screenPoint, int skip)
        {
            List<string> hits = PickAll(ctx, screenPoint);
            if (hits.Count == 0) return null;
            return hits[Math.Min(Math.Max(0, skip), hits.Count - 1)];
        }

        private static bool Inside(BoxFrame f, double l, double t, double r, double b, PointD screen)
        {
            double u, v;
            f.FromScreen(screen, out u, out v);
            return u >= l && u <= r && v >= t && v <= b;
        }
    }
}
