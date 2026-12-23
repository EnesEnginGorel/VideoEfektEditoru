using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G57-B katman komutları: fitClip (Sığdır / Doldur) ve applyAnimation (Giriş / Çıkış hazırları, Ken Burns).
    /// applyAnimation SİHİR YAPMAZ: sıradan keyframe ÜRETİR; sonradan setKeyframe / zaman çizgisiyle elle düzenlenir.
    /// </summary>
    internal static class LayerCommands
    {
        public static readonly string[] Presets = { "fade", "slideLeft", "slideRight", "slideUp", "slideDown", "zoomIn", "zoomOut", "spin", "bounce", "kenBurns" };
        public static readonly string[] Kinds = { "in", "out" };

        /// <summary>Kayma uzaklığı (tuvalin oranı): 0,3 = tuvalin %30'u kadar.</summary>
        public const double SlideDistance = 0.3;
        /// <summary>Ken Burns: bütün klip boyunca ölçek çarpanı ve kayma (tuval oranı).</summary>
        public const double KenBurnsZoom = 1.15, KenBurnsDx = 0.02, KenBurnsDy = -0.01;
        public const int DefaultDurationMs = 500;
        /// <summary>C62: kenBurns 'amount' aralığı (ölçek çarpanı).</summary>
        public const double KenBurnsMinAmount = 1.0, KenBurnsMaxAmount = 2.0;

        internal static JObject FitProps()
        {
            return new JObject
            {
                ["id"] = S.Str("Video/görüntü klibinin kimliği, ör. \"cl_1\"."),
                ["mode"] = S.Enum("fit = tuvale SIĞDIR (scale 1; hiçbir yer kesilmez, kenarlarda boşluk kalabilir) | fill = tuvali DOLDUR (tuval tamamen kaplanır, taşan kısım kesilir).", "fit", "fill")
            };
        }

        internal static JObject AnimationProps()
        {
            return new JObject
            {
                ["id"] = S.Str("Klip (cl_) ya da yazı (tx_) kimliği."),
                ["preset"] = S.Enum("Hazır: fade (belir/sön) · slideLeft/Right/Up/Down (kayarak; yön = hareket yönü) · zoomIn (büyüyerek) · zoomOut (küçülerek) · spin (dönerek) · bounce (zıplayarak) · kenBurns (tüm klip boyunca yavaş yakınlaş + kay; foto için).", Presets),
                ["kind"] = S.Enum("in = girişte (klibin başından), out = çıkışta (klibin sonuna doğru). kenBurns için verilmez (tüm klibi kaplar).", Kinds),
                ["durationMs"] = S.Int("Animasyon süresi, ms (varsayılan " + DefaultDurationMs + "); klip süresinden uzun olamaz.", 1),
                ["ease"] = S.Str("İlk parçanın eğrisi (varsayılan: giriş outCubic, çıkış inCubic). Eğri adları: listCurves."),
                ["amount"] = S.Num("Yalnız kenBurns: yakınlaşma çarpanı 1,0–2,0 (varsayılan 1,15; 1,0 = yakınlaşma yok). Ölçek hiçbir an mevcut ölçeğin altına inmez (kenar açılmaz).", 1.0, 2.0),
                ["direction"] = S.Enum("Yalnız kenBurns: in = mevcut ölçekten amount'a yakınlaş (varsayılan), out = amount'tan mevcut ölçeğe uzaklaş.", "in", "out")
            };
        }

        // ---------------------------------------------------------------- fitClip

        public static void FitClip(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            ClipItem clip = c.Doc.FindClip(id);
            if (clip == null)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.beat.noClipWithId", "'{0}' kimlikli klip bulunamadı.", id), Suggest.Hint(id, c.Doc.Tracks.SelectMany(t => t.Clips).Where(x => x.Transform != null).Select(x => x.Id), Msg.T("engine.label.pictureClips", "görüntülü klipler")), p + ".id");
                return;
            }
            if (clip.Transform == null) { c.Err(ErrorCodes.InvalidValue, Msg.T("engine.layer.audioClipHasNoPictureIt", "Ses klibinin ('{0}') görüntüsü yok: sığdırılamaz.", id), Msg.T("engine.layer.fitFillApplyToVideoAnd", "sığdır/doldur video ve görüntü klibinde olur"), p + ".id"); return; }
            MediaRef media = c.Doc.FindMedia(clip.Media);
            if (media == null || media.Width < 1 || media.Height < 1)
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.layer.theMediaSizeOfClipIs", "'{0}' klibinin medya boyutu bilinmiyor: sığdırılamaz.", id), Msg.T("engine.layer.theMediaWidthHeightMustBe", "medyanın genişlik/yükseklik bilgisi havuzda olmalı (addMedia)"), p + ".id");
                return;
            }
            bool fill = (string)a["mode"] == "fill";
            double scale = FitScale(c.Doc.Canvas.Width, c.Doc.Canvas.Height, media.Width, media.Height, fill);
            foreach (string path in new[] { "transform.scale", "transform.x", "transform.y", "transform.rotationDeg" })
                if (!TimelineCommands.NotAnimated(c, clip, path, p)) return;
            clip.Transform.Scale = scale;
            clip.Transform.X = 0.5;
            clip.Transform.Y = 0.5;
            clip.Transform.RotationDeg = 0;
            clip.Transform.AnchorX = clip.Transform.AnchorY = 0.5;   // odak ortada değilken "ortala + doldur" kenarda boşluk bırakırdı
        }

        /// <summary>
        /// Sığdır: scale 1 (motor "scale 1 = tuvale sığacak boy" der). Doldur: tuvali TAMAMEN kaplayan en küçük ölçek =
        /// (tuvalin görüntüye oranı)nın büyüğü / küçüğü. Örn. 16:9 video 9:16 tuvalde: sığdır boyu 1080 geniş, doldurmak için 1920/608 = 3,16 kat.
        /// </summary>
        public static double FitScale(int canvasW, int canvasH, int mediaW, int mediaH, bool fill)
        {
            if (!fill) return 1.0;
            double rw = (double)canvasW / mediaW, rh = (double)canvasH / mediaH;
            return Math.Max(rw, rh) / Math.Min(rw, rh);
        }

        // ---------------------------------------------------------------- applyAnimation

        private sealed class Plan
        {
            public string Path;
            public long From, To;          // anahtar penceresi (öğenin yerel ms'si)
            public double Away;            // "uzak" değer (giriş başında / çıkış sonunda)
            public bool IsIn;
            public bool Bounce;
        }

        public static void ApplyAnimation(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            IAnimatable owner;
            TransformData t;
            long length;
            ClipItem clip = c.Doc.FindClip(id);
            if (clip != null)
            {
                if (clip.Transform == null) { c.Err(ErrorCodes.InvalidValue, Msg.T("engine.layer.audioClipHasNoPictureAn", "Ses klibinin ('{0}') görüntüsü yok: animasyon uygulanamaz.", id), Msg.T("engine.layer.animationsApplyToVideoImageClips", "animasyon video/görüntü klibinde ve yazıda olur"), p + ".id"); return; }
                owner = clip; t = clip.Transform; length = Timeline.ClipLengthMs(clip);
            }
            else
            {
                TextItem text = c.Doc.FindText(id);
                if (text == null)
                {
                    c.Err(ErrorCodes.NotFound, Msg.T("engine.layer.noClipOrTextWithId", "'{0}' kimlikli klip ya da yazı bulunamadı.", id),
                        Suggest.Hint(id, c.Doc.Tracks.SelectMany(tr => tr.Clips.Where(x => x.Transform != null).Select(x => x.Id).Concat(tr.Texts.Select(x => x.Id))), Msg.T("engine.label.animatableItems", "animasyon uygulanabilen öğeler")), p + ".id");
                    return;
                }
                owner = text; t = text.Transform; length = text.DurationMs;
            }

            string preset = (string)a["preset"];
            bool kenBurns = preset == "kenBurns";
            string kind = a["kind"] != null ? (string)a["kind"] : null;
            if (!kenBurns && kind == null)
            {
                c.Err(ErrorCodes.MissingArg, Msg.T("engine.layer.needsKindInEntranceOrOut", "'{0}' için 'kind' gerekir: in (giriş) ya da out (çıkış).", preset), Msg.T("engine.layer.eGIdPresetKindIn", "örn. {{\"id\":\"{0}\",\"preset\":\"{1}\",\"kind\":\"in\"}}", id, preset), p + ".kind");
                return;
            }
            if (kenBurns && kind != null)
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.layer.kenburnsLastsForTheWholeClip", "kenBurns tüm klip boyunca sürer: 'kind' verilmez."), Msg.T("engine.layer.removeKindOrUseFadeZoomin", "kind'ı kaldırın (ya da giriş/çıkış için fade, zoomIn… kullanın)"), p + ".kind");
                return;
            }
            // C62: kenBurns'e özel 'amount' (yakınlaşma çarpanı) ve 'direction' (in|out)
            double amount = KenBurnsZoom;
            bool kenIn = true;
            if (!kenBurns && (a["amount"] != null || a["direction"] != null))
            {
                string field = a["amount"] != null ? "amount" : "direction";
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.layer.isOnlyUsedWithKenburnsThe", "'{0}' yalnız kenBurns için kullanılır; '{1}' giriş/çıkışı 'kind' ile belirlenir.", field, preset),
                    Msg.T("engine.layer.inKenburnsAmount102", "kenBurns'te yakınlaşmayı amount (1,0–2,0), yönünü direction (in|out) verir"), p + "." + field);
                return;
            }
            if (kenBurns && a["amount"] != null)
            {
                amount = CommandContext.Double(a, "amount");
                if (double.IsNaN(amount) || amount < KenBurnsMinAmount || amount > KenBurnsMaxAmount)
                {
                    c.Err(ErrorCodes.OutOfRange, Msg.T("engine.layer.amountMustBeInGot", "'amount' {0}–{1} aralığında olmalı, verilen {2}.", KenBurnsMinAmount.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), KenBurnsMaxAmount.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), Suggest.Num(amount)), Msg.T("engine.layer.v10NoZoom115", "1,0 = yakınlaşma yok, 1,15 = varsayılan hafif yakınlaşma, 2,0 = iki kat"), p + ".amount");
                    return;
                }
            }
            if (kenBurns && a["direction"] != null) kenIn = (string)a["direction"] != "out";
            long dur = a["durationMs"] != null ? CommandContext.Long(a, "durationMs") : DefaultDurationMs;
            if (kenBurns) dur = length;
            if (dur > length)
            {
                c.Err(ErrorCodes.OutOfRange, Msg.T("engine.layer.durationmsCannotBeLongerThanThe", "'durationMs' öğenin süresinden ({0} ms) uzun olamaz, verilen {1}.", length, dur), Msg.T("engine.layer.validRange1", "geçerli aralık 1..{0}", length), p + ".durationMs");
                return;
            }
            string ease = a["ease"] != null ? (string)a["ease"] : (kind == "out" ? "inCubic" : "outCubic");
            string easeErr;
            if (!MyProject.Effects.Easing.IsValid(ease, out easeErr))
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.layer.unknownCurve", "Bilinmeyen eğri: '{0}'.", ease), Suggest.Hint(ease, MyProject.Effects.Easing.Names, Msg.T("engine.label.validCurves", "geçerli eğriler")), p + ".ease");
                return;
            }

            bool isIn = kind != "out";
            long from = isIn ? 0 : length - dur, to = isIn ? dur : length;
            var plans = new List<Plan>();
            Func<string, double> restOf = path =>
            {
                double b = 0;
                AnimPaths.TryGetBase(owner, path, out b);
                List<Keyframe> keys;
                owner.Animations.TryGetValue(path, out keys);
                return Animatable.Evaluate(b, keys, (double)(isIn ? to : from));
            };

            switch (preset)
            {
                case "fade":
                    plans.Add(new Plan { Path = "transform.opacity", Away = 0.0 });
                    break;
                case "slideLeft": plans.Add(Slide("transform.x", -1, isIn, restOf)); break;
                case "slideRight": plans.Add(Slide("transform.x", +1, isIn, restOf)); break;
                case "slideUp": plans.Add(Slide("transform.y", -1, isIn, restOf)); break;
                case "slideDown": plans.Add(Slide("transform.y", +1, isIn, restOf)); break;
                case "zoomIn": plans.Add(new Plan { Path = "transform.scale", Away = restOf("transform.scale") * (isIn ? 0.5 : 1.5) }); break;
                case "zoomOut": plans.Add(new Plan { Path = "transform.scale", Away = restOf("transform.scale") * (isIn ? 1.5 : 0.5) }); break;
                case "spin": plans.Add(new Plan { Path = "transform.rotationDeg", Away = restOf("transform.rotationDeg") + (isIn ? -180.0 : 180.0) }); break;
                case "bounce": plans.Add(new Plan { Path = "transform.scale", Away = 0.01, Bounce = true }); break;
                case "kenBurns": break;   // aşağıda ayrı
                default:
                    c.Err(ErrorCodes.InvalidValue, Msg.T("engine.layer.unknownReadyAnimation", "Bilinmeyen hazır animasyon: '{0}'.", preset), Suggest.Hint(preset, Presets, Msg.T("engine.label.validPresets", "geçerli hazırlar")), p + ".preset");
                    return;
            }

            // Çakışma: yazılacak pencerede o yolda zaten anahtar varsa sessizce üstüne yazma, söyle
            IEnumerable<string> paths = kenBurns ? new[] { "transform.scale", "transform.x", "transform.y" } : plans.Select(x => x.Path);
            foreach (string path in paths)
            {
                List<Keyframe> keys;
                if (!owner.Animations.TryGetValue(path, out keys) || keys.Count == 0) continue;
                long lo = kenBurns ? 0 : from, hi = kenBurns ? length : to;
                if (keys.Any(k => k.TMs >= lo && k.TMs <= hi))
                {
                    c.Err(ErrorCodes.InvalidValue, Msg.T("engine.layer.alreadyHasKeyframesBetweenAndMs", "'{0}' alanında {1}..{2} ms aralığında zaten keyframe var (tMs: {3}): hazır animasyon onların üstüne yazmaz.", path, lo, hi, Animatable.KeysText(keys.Where(k => k.TMs >= lo && k.TMs <= hi))),
                        Msg.T("engine.layer.clearThemFirstCommandClearkeyframesArgs", "önce temizleyin: {{\"command\":\"clearKeyframes\",\"args\":{{\"id\":\"{0}\",\"path\":\"{1}\"}}}} ya da animasyonu başka bir süreyle verin", id, path), p + ".preset");
                    return;
                }
            }

            if (kenBurns)
            {
                // Ölçek HER ZAMAN mevcut ölçekten (s0) büyüğe gider, hiçbir an s0'ın altına inmez: fitClip "fill" ile kenara oturtulmuş
                // görselde (s0 = tuvali tam kaplayan ölçek) kenarda siyah açılmaz. "in": s0 → s0×amount; "out": s0×amount → s0 (yakından başlar, sonda s0'a oturur).
                double s0 = t.Scale, x0 = t.X, y0 = t.Y;
                double sBig = s0 * amount;
                // Kayma yakınlaştırma payıyla orantılı: pay (amount−1)/2 kadar kenar boşluğu doğar, kayma onu aşarsa kenar açılır.
                // Varsayılan amount (1,15) için sabitler AYNEN kullanılır (eski çıktı bayt bayt aynı); başka amount'ta kayma (amount−1)/0,15 ile ölçeklenir.
                double shiftFactor = amount == KenBurnsZoom ? 1.0 : (amount - 1.0) / (KenBurnsZoom - 1.0);
                double dx = KenBurnsDx * shiftFactor, dy = KenBurnsDy * shiftFactor;
                if (!kenIn)
                {
                    // out: aynı yolun TERSİ — büyük ölçek + kaymış konumdan başlayıp s0 / x0 / y0'a döner
                    Write(owner, "transform.scale", new[] { Key(0, sBig, "linear"), Key(length, s0, "linear") });
                    Write(owner, "transform.x", new[] { Key(0, x0 + dx, "linear"), Key(length, x0, "linear") });
                    Write(owner, "transform.y", new[] { Key(0, y0 + dy, "linear"), Key(length, y0, "linear") });
                    return;
                }
                Write(owner, "transform.scale", new[] { Key(0, s0, "linear"), Key(length, sBig, "linear") });
                Write(owner, "transform.x", new[] { Key(0, x0, "linear"), Key(length, x0 + dx, "linear") });
                Write(owner, "transform.y", new[] { Key(0, y0, "linear"), Key(length, y0 + dy, "linear") });
                return;
            }

            foreach (Plan pl in plans)
            {
                double rest = restOf(pl.Path);
                Keyframe[] keys;
                if (pl.Bounce)
                {
                    // Zıpla: 0'dan başla, hedefin %115'ine taş, hedefe otur. (Çıkışta aynısı ters sırada.)
                    long mid = (long)Math.Round(dur * 0.6);
                    keys = isIn
                        ? new[] { Key(from, pl.Away, "outCubic"), Key(from + mid, rest * 1.15, "inOutQuad"), Key(to, rest, "linear") }
                        : new[] { Key(from, rest, "inOutQuad"), Key(to - (dur - mid), rest * 1.15, "inCubic"), Key(to, pl.Away, "linear") };
                    keys = keys.OrderBy(k => k.TMs).ToArray();
                    // çok kısa sürede (1–2 ms) ara anahtar uçlarla çakışabilir: tekrarlayan tMs'i at
                    keys = keys.GroupBy(k => k.TMs).Select(g => g.First()).ToArray();
                }
                else
                {
                    keys = isIn
                        ? new[] { Key(from, pl.Away, ease), Key(to, rest, "linear") }
                        : new[] { Key(from, rest, ease), Key(to, pl.Away, "linear") };
                }
                // aralık dışı alanlara taşmasın (ölçek ≥ 0,01, dönme ±3600, opaklık 0..1)
                foreach (Keyframe k in keys) k.V = Clamp(pl.Path, k.V);
                Write(owner, pl.Path, keys);
            }
        }

        private static Plan Slide(string path, int dir, bool isIn, Func<string, double> restOf)
        {
            // dir: hareket yönü (−1 sol/yukarı, +1 sağ/aşağı). Girişte karşı taraftan gelir, çıkışta o yöne gider.
            double rest = restOf(path);
            return new Plan { Path = path, Away = isIn ? rest - dir * SlideDistance : rest + dir * SlideDistance };
        }

        private static Keyframe Key(long tMs, double v, string ease)
        {
            return new Keyframe { TMs = tMs, V = v, Ease = ease };
        }

        private static double Clamp(string path, double v)
        {
            double min, max;
            return AnimPaths.TryRange(path, out min, out max) ? Math.Max(min, Math.Min(max, v)) : v;
        }

        private static void Write(IAnimatable owner, string path, IEnumerable<Keyframe> keys)
        {
            List<Keyframe> list;
            if (!owner.Animations.TryGetValue(path, out list)) { list = new List<Keyframe>(); owner.Animations[path] = list; }
            foreach (Keyframe k in keys) Animatable.Upsert(list, k);
            AnimPaths.SetBase(owner, path, list[0].V);   // taban değer = ilk anahtar (setKeyframe ile aynı kural)
        }
    }
}
