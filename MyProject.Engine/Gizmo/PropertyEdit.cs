using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Gizmo
{
    /// <summary>
    /// Bir sayı alanının değerini değiştirme KURALI (tuvaldeki sürükleme ve denetçideki kutular AYNI kuralı kullanır — Premiere/CapCut davranışı):
    ///   • o yolda anahtar VARSA            → oynatma kafasındaki ana ANAHTAR yazılır (aynı anda anahtar varsa değeri güncellenir, yoksa yenisi eklenir);
    ///   • anahtar yok ama Otomatik keyframe AÇIKSA → kafaya anahtar konur (alan animasyonlu olur);
    ///   • hiçbiri değilse                  → düz (sabit) değer değişir.
    /// Böylece kullanıcı keyframe'li bir değeri kaydırıcıdan oynatınca "doğrudan değiştirilemez" hatası görmez.
    /// Çıktı komut dizisidir ([{"command","args"}]); atomik çalıştırılır (ExecuteBatch / ExecuteGesture).
    /// </summary>
    public static class PropertyEdit
    {
        /// <summary>Alanda en az bir anahtar var mı?</summary>
        public static bool HasKeys(ProjectDocument doc, string ownerId, string path)
        {
            IAnimatable owner = doc.FindAnimatable(ownerId);
            return owner != null && AnimPaths.IsAnimated(owner, path);
        }

        /// <summary>
        /// Değişiklikleri komutlara çevirir. changes: yol → yeni değer (ör. "transform.x" → 0,62). Değerler alanın aralığına sıkıştırılır.
        /// playheadMs proje zamanıdır; anahtarın tMs'i öğenin başına göre hesaplanır (kamerada proje başından).
        /// Öğe yoksa boş dizi.
        /// </summary>
        public static JArray Build(ProjectDocument doc, IEffectSource effects, string ownerId, IList<KeyValuePair<string, double>> changes, long playheadMs, bool autoKey)
        {
            var commands = new JArray();
            IAnimatable owner = doc.FindAnimatable(ownerId);
            if (owner == null || changes == null || changes.Count == 0) return commands;
            long local = Math.Max(0, playheadMs - doc.OriginOf(owner));

            var plain = new List<KeyValuePair<string, double>>();
            // maske: bir maske yolunda anahtar varsa setMask eski mask.* anahtarlarını SİLERDİ → bütün maske değişiklikleri anahtar yoluna gider
            bool maskKeyed = owner.Animations.Any(kv => kv.Key.StartsWith("mask.", StringComparison.Ordinal) && kv.Value.Count > 0);
            foreach (KeyValuePair<string, double> ch in changes)
            {
                double v = Clamp(doc, effects, owner, ch.Key, ch.Value);
                bool keyed = AnimPaths.IsAnimated(owner, ch.Key) || autoKey || (maskKeyed && ch.Key.StartsWith("mask.", StringComparison.Ordinal));
                if (keyed)
                {
                    var args = new JObject { ["id"] = ownerId, ["path"] = ch.Key, ["tMs"] = local, ["v"] = Suggest.NumToken(v) };
                    List<Keyframe> keys;
                    if (owner.Animations.TryGetValue(ch.Key, out keys))
                    {
                        Keyframe same = keys.FirstOrDefault(k => k.TMs == local);
                        if (same != null && same.Ease != Animatable.DefaultEase) args["ease"] = same.Ease;   // var olan anahtarın eğrisini koru
                    }
                    commands.Add(Cmd("setKeyframe", args));
                }
                else plain.Add(new KeyValuePair<string, double>(ch.Key, v));
            }
            AddPlain(commands, doc, owner, ownerId, plain);
            return commands;
        }

        /// <summary>Tek alan için kısayol.</summary>
        public static JArray Build(ProjectDocument doc, IEffectSource effects, string ownerId, string path, double value, long playheadMs, bool autoKey)
        {
            return Build(doc, effects, ownerId, new List<KeyValuePair<string, double>> { new KeyValuePair<string, double>(path, value) }, playheadMs, autoKey);
        }

        // ---------------------------------------------------------------- düz (anahtarsız) değerler

        private static void AddPlain(JArray commands, ProjectDocument doc, IAnimatable owner, string id, List<KeyValuePair<string, double>> plain)
        {
            if (plain.Count == 0) return;
            if (owner is CameraData)
            {
                var a = new JObject();
                foreach (var kv in plain) a[kv.Key] = Suggest.NumToken(kv.Value);   // kamera yolları: x, y, zoom, rotationDeg
                commands.Add(Cmd("setCamera", a));
                return;
            }

            var transform = new JObject { ["id"] = id };
            JObject crop = null;
            MaskData mask = null;
            var clipArgs = new JObject { ["id"] = id };
            foreach (var kv in plain)
            {
                string path = kv.Key;
                JToken val = Suggest.NumToken(kv.Value);
                if (path.StartsWith("transform.crop.", StringComparison.Ordinal))
                {
                    if (crop == null) crop = new JObject();
                    crop[path.Substring("transform.crop.".Length)] = val;
                }
                else if (path.StartsWith("transform.", StringComparison.Ordinal)) transform[path.Substring("transform.".Length)] = val;
                else if (path.StartsWith("mask.", StringComparison.Ordinal))
                {
                    if (mask == null) mask = MaskOf(owner).Clone();
                    string f = path.Substring("mask.".Length);
                    double d = kv.Value;
                    if (f == "x") mask.X = d; else if (f == "y") mask.Y = d; else if (f == "w") mask.W = d; else if (f == "h") mask.H = d; else if (f == "feather") mask.Feather = d;
                }
                else if (path.StartsWith("params.", StringComparison.Ordinal))
                    commands.Add(Cmd("setParam", new JObject { ["id"] = id, ["name"] = path.Substring("params.".Length), ["value"] = val }));
                else if (path == "intensity" || path == "mix")
                    commands.Add(Cmd("setItem", new JObject { ["id"] = id, [path] = val }));
                else if (path == "speed" || path == "volume")
                    clipArgs[path] = val;
            }
            if (crop != null) transform["crop"] = crop;
            if (transform.Properties().Count() > 1) commands.Add(Cmd("setTransform", transform));
            if (clipArgs.Properties().Count() > 1) commands.Add(Cmd("setClip", clipArgs));
            if (mask != null)
                commands.Add(Cmd("setMask", new JObject
                {
                    ["id"] = id,
                    ["mask"] = new JObject
                    {
                        ["shape"] = mask.Shape, ["x"] = Suggest.NumToken(mask.X), ["y"] = Suggest.NumToken(mask.Y), ["w"] = Suggest.NumToken(mask.W), ["h"] = Suggest.NumToken(mask.H),
                        ["feather"] = Suggest.NumToken(mask.Feather), ["invert"] = mask.Invert
                    }
                }));
        }

        private static MaskData MaskOf(IAnimatable owner)
        {
            var c = owner as ClipItem;
            if (c != null && c.Mask != null) return c.Mask;
            var e = owner as EffectItem;
            if (e != null && e.Mask != null) return e.Mask;
            return new MaskData();
        }

        private static JObject Cmd(string name, JObject args)
        {
            return new JObject { ["command"] = name, ["args"] = args };
        }

        // ---------------------------------------------------------------- aralık

        /// <summary>Değeri alanın geçerli aralığına sıkıştırır (efekt parametresinde tanımdaki min..max; tamsayı/seçim aşağı yuvarlanır).</summary>
        public static double Clamp(ProjectDocument doc, IEffectSource effects, IAnimatable owner, string path, double v)
        {
            double min, max;
            if (AnimPaths.TryRange(path, out min, out max)) return Math.Max(min, Math.Min(max, v));
            var e = owner as EffectItem;
            if (e != null && path.StartsWith("params.", StringComparison.Ordinal) && effects != null)
            {
                EffectDescriptor d = effects.Resolve(e.Effect);
                EffectParam p = d == null ? null : d.Params.FirstOrDefault(x => x.Name == path.Substring("params.".Length));
                if (p != null)
                {
                    double c = Math.Max(p.Min, Math.Min(p.Max, v));
                    return p.IsDiscrete ? Math.Floor(c + 1e-4) : c;
                }
            }
            return v;
        }
    }
}
