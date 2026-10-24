using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MyProject.Effects;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Komut gövdeleri. Argümanlar buraya şema doğrulamasından GEÇMİŞ gelir (tür/zorunlu/aralık tamam);
    /// burada yalnız anlamsal kurallar denetlenir: efekt var mı, parametre var mı, medya süresi, kimlik var mı.
    /// Hata varsa sessizce düzeltmek yerine hatayı yazarız ki LLM neyin yanlış olduğunu öğrensin.
    /// </summary>
    internal static class EffectCommands
    {
        private static readonly Regex ColorRegex = new Regex(@"^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
        private static readonly string[] Curves = { "exp", "linear", "smooth", "bounce" };

        // ---------------------------------------------------------------- Şemalar

        private static JObject EnvelopeSchema()
        {
            return S.Obj(new JObject
            {
                ["attackMs"] = S.Int("Yükseliş süresi (ms).", 0, 60000),
                ["holdMs"] = S.Int("Tepede tutma süresi (ms).", 0, 60000),
                ["decayMs"] = S.Int("Sönüm süresi (ms).", 0, 60000),
                ["curve"] = S.Enum("Sönüm eğrisi.", Curves)
            }, null, "Zarf; verilmeyen alanlar efektin varsayılanından gelir. attack+hold+decay toplamı 1..60000 ms olmalı.");
        }

        private static void AddCommonFields(JObject p)
        {
            p["params"] = S.FreeObj("Parametre adı → değer (sayı ya da \"#RRGGBB\"). Efektin tanımındaki adlar ve aralıklar geçerlidir; verilmeyenler varsayılan olur.");
            p["envelope"] = EnvelopeSchema();
            p["intensity"] = S.Num("Genel şiddet çarpanı, 0..4 (varsayılan 1).", 0, 4);
            p["mix"] = S.Num("Orijinalle karışım, 0..1 (1 = tam efekt).", 0, 1);
            p["seed"] = S.Int("Rastgelelik tohumu, 1..16777215 (verilmezse üretilir ve belgeye yazılır).", 1, 16777215);
            p["label"] = S.Str("İsteğe bağlı kısa ad.");
        }

        internal static JObject ItemProps(bool forAdd)
        {
            var p = new JObject
            {
                ["effect"] = S.Str("Efekt kodu, ör. \"shake\" (kullanıcının efektleri \"user/<kod>\")."),
                ["startMs"] = S.Int("Efektin başladığı an, milisaniye (medya varsa süreden küçük olmalı).", 0)
            };
            AddCommonFields(p);
            p["index"] = S.Int("Zincirdeki yer, 0 tabanlı (verilmezse sona eklenir).", 0);
            return p;
        }

        internal static JObject PackItemProps()
        {
            var p = new JObject
            {
                ["effect"] = S.Str("Efekt kodu."),
                ["offsetMs"] = S.Int("Paketin başlangıcına göre kayma, ms.", 0)
            };
            AddCommonFields(p);
            return p;
        }

        internal static JObject SetItemProps()
        {
            var p = new JObject
            {
                ["id"] = S.Str("Efekt öğesinin kimliği."),
                ["startMs"] = S.Int("Yeni başlangıç anı, ms.", 0)
            };
            p["envelope"] = EnvelopeSchema();
            p["intensity"] = S.Num("Genel şiddet çarpanı, 0..4.", 0, 4);
            p["mix"] = S.Num("Orijinalle karışım, 0..1.", 0, 1);
            p["seed"] = S.Int("Rastgelelik tohumu, 1..16777215.", 1, 16777215);
            p["label"] = S.Str("Kısa ad (boş metin = adı kaldır).");
            return p;
        }

        // ---------------------------------------------------------------- Komutlar

        public static void SetMedia(CommandContext c, JObject a, string p)
        {
            string fpsText = (string)a["fps"];
            FrameRate rate;
            if (!FrameRate.TryParse(fpsText, out rate) || !rate.IsValid)
            {
                c.Err(ErrorCodes.InvalidValue, "'fps' anlaşılamadı: \"" + fpsText + "\".", "kesir olarak verin: \"30/1\", \"30000/1001\", \"25/1\"", p + ".fps");
                return;
            }
            string path = (string)a["path"];
            if (string.IsNullOrWhiteSpace(path))
            {
                c.Err(ErrorCodes.InvalidValue, "'path' boş olamaz.", "video dosyasının yolunu verin", p + ".path");
                return;
            }
            long duration = CommandContext.Long(a, "durationMs");
            string sourcePath = a["sourcePath"] != null && a["sourcePath"].Type == JTokenType.String ? (string)a["sourcePath"] : null;
            c.Doc.Fps = rate.ToString();
            c.Doc.Media = new MediaRef
            {
                Path = path,
                SourcePath = string.IsNullOrWhiteSpace(sourcePath) ? null : sourcePath,
                DurationMs = duration,
                Width = (int)CommandContext.Long(a, "width"),
                Height = (int)CommandContext.Long(a, "height")
            };
            foreach (EffectItem i in c.Doc.AllItems().Where(i => i.StartMs >= duration))
                c.Warnings.Add("'" + i.Id + "' efektinin başlangıcı (" + i.StartMs + " ms) yeni medya süresinin (" + duration + " ms) dışında kalıyor.");
        }

        public static void AddEffect(CommandContext c, JObject a, string p)
        {
            Track track = c.Doc.EffectsTrack;
            int index = track.Items.Count;
            if (a["index"] != null)
            {
                index = (int)CommandContext.Long(a, "index");
                if (index > track.Items.Count)
                {
                    c.Err(ErrorCodes.OutOfRange, "'index' 0.." + track.Items.Count + " aralığında olmalı, verilen " + index + ".",
                        "geçerli aralık 0.." + track.Items.Count + " (zincirde " + track.Items.Count + " efekt var)", p + ".index");
                    return;
                }
            }
            EffectItem item = BuildItem(c, a, p, CommandContext.Long(a, "startMs"), p + ".startMs");
            if (item == null) return;
            item.Id = c.Doc.NextId("fx");
            track.Items.Insert(index, item);
            c.Created.Add(item.Id);
        }

        public static void RemoveItem(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            foreach (Track t in c.Doc.Tracks)
            {
                EffectItem item = t.Items.FirstOrDefault(i => i.Id == id);
                if (item == null) continue;
                t.Items.Remove(item);
                return;
            }
            ItemNotFound(c, id, p + ".id");
        }

        public static void SetParam(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            EffectItem item = c.Doc.FindItem(id);
            if (item == null) { ItemNotFound(c, id, p + ".id"); return; }
            EffectDescriptor desc = ResolveEffect(c, item.Effect, p + ".id");
            if (desc == null) return;

            string name = (string)a["name"];
            EffectParam param = desc.Params.FirstOrDefault(x => x.Name == name);
            if (param == null)
            {
                c.Err(ErrorCodes.UnknownParam, "'" + item.Effect + "' efektinde '" + name + "' adlı parametre yok.",
                    Suggest.Hint(name, desc.Params.Select(x => x.Name), "geçerli parametreler"), p + ".name");
                return;
            }
            JToken value = CoerceParam(c, param, a["value"], p + ".value");
            if (value == null) return;
            item.Params[name] = value;
        }

        public static void SetItem(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            EffectItem item = c.Doc.FindItem(id);
            if (item == null) { ItemNotFound(c, id, p + ".id"); return; }
            if (!a.Properties().Any(x => x.Name != "id"))
            {
                c.Err(ErrorCodes.MissingArg, "'setItem' için en az bir değiştirilecek alan gerekir.",
                    "şunlardan en az birini verin: startMs, intensity, mix, seed, label, envelope", p);
                return;
            }
            if (a["startMs"] != null)
            {
                long start = CommandContext.Long(a, "startMs");
                if (!CheckInsideMedia(c, start, p + ".startMs", "startMs")) return;
                item.StartMs = start;
            }
            if (a["intensity"] != null) item.Intensity = CommandContext.Double(a, "intensity");
            if (a["mix"] != null) item.Mix = CommandContext.Double(a, "mix");
            if (a["seed"] != null) item.Seed = (int)CommandContext.Long(a, "seed");
            if (a["label"] != null) item.Label = LabelOrNull((string)a["label"]);
            if (a["envelope"] != null)
            {
                EnvelopeData env = ResolveEnvelope(c, item.Envelope, (JObject)a["envelope"], p + ".envelope");
                if (env == null) return;
                item.Envelope = env;
            }
        }

        public static void MoveItem(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            foreach (Track t in c.Doc.Tracks)
            {
                EffectItem item = t.Items.FirstOrDefault(i => i.Id == id);
                if (item == null) continue;
                int to = (int)CommandContext.Long(a, "toIndex");
                if (to >= t.Items.Count)
                {
                    c.Err(ErrorCodes.OutOfRange, "'toIndex' 0.." + (t.Items.Count - 1) + " aralığında olmalı, verilen " + to + ".",
                        "geçerli aralık 0.." + (t.Items.Count - 1) + " (zincirde " + t.Items.Count + " efekt var)", p + ".toIndex");
                    return;
                }
                t.Items.Remove(item);
                t.Items.Insert(to, item);
                return;
            }
            ItemNotFound(c, id, p + ".id");
        }

        public static void PlacePack(CommandContext c, JObject a, string p)
        {
            long at = CommandContext.Long(a, "atMs");
            if (!CheckInsideMedia(c, at, p + ".atMs", "atMs")) return;
            int? packId = a["sourcePackId"] != null ? (int?)CommandContext.Long(a, "sourcePackId") : null;
            Track track = c.Doc.EffectsTrack;
            var items = (JArray)a["items"];
            for (int i = 0; i < items.Count; i++)
            {
                var ia = (JObject)items[i];
                string ip = p + ".items[" + i + "]";
                long start = at + CommandContext.Long(ia, "offsetMs");
                EffectItem item = BuildItem(c, ia, ip, start, ip + ".offsetMs");
                if (item == null) return;
                item.SourcePackId = packId;
                item.Id = c.Doc.NextId("fx");
                track.Items.Add(item);
                c.Created.Add(item.Id);
            }
        }

        public static void AddMarker(CommandContext c, JObject a, string p)
        {
            long at = CommandContext.Long(a, "atMs");
            if (!CheckInsideMedia(c, at, p + ".atMs", "atMs")) return;
            c.Doc.Markers.Add(new Marker { Id = c.Doc.NextId("mk"), AtMs = at, Label = a["label"] != null ? LabelOrNull((string)a["label"]) : null });
            c.Created.Add(c.Doc.Markers[c.Doc.Markers.Count - 1].Id);
        }

        public static void RemoveMarker(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            Marker m = c.Doc.FindMarker(id);
            if (m == null)
            {
                c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli işaret bulunamadı.",
                    Suggest.Hint(id, c.Doc.Markers.Select(x => x.Id), "mevcut işaretler"), p + ".id");
                return;
            }
            c.Doc.Markers.Remove(m);
        }

        // ---------------------------------------------------------------- Ortak parçalar

        /// <summary>addEffect/placePack öğesini doğrulayıp kurar (kimlik atamaz). Hata varsa null.</summary>
        private static EffectItem BuildItem(CommandContext c, JObject a, string p, long startMs, string startPath)
        {
            int errorsBefore = c.Errors.Count;
            EffectDescriptor desc = ResolveEffect(c, (string)a["effect"], p + ".effect");
            if (desc == null) return null;
            if (!CheckInsideMedia(c, startMs, startPath, "startMs")) return null;

            JObject given = a["params"] as JObject;
            JObject prms = ResolveParams(c, desc, given, null, p + ".params");
            EnvelopeData env = ResolveEnvelope(c, ToData(desc.Meta.Envelope), a["envelope"] as JObject, p + ".envelope");
            if (c.Errors.Count > errorsBefore) return null;

            return new EffectItem
            {
                Effect = (string)a["effect"],
                Label = a["label"] != null ? LabelOrNull((string)a["label"]) : null,
                StartMs = startMs,
                Seed = a["seed"] != null ? (int)CommandContext.Long(a, "seed") : c.Rng.Next(1, 16777216),
                Intensity = a["intensity"] != null ? CommandContext.Double(a, "intensity") : 1.0,
                Mix = a["mix"] != null ? CommandContext.Double(a, "mix") : 1.0,
                Params = prms,
                Envelope = env
            };
        }

        private static EffectDescriptor ResolveEffect(CommandContext c, string code, string path)
        {
            EffectDescriptor d = c.Effects.Resolve(code);
            if (d != null) return d;
            c.Err(ErrorCodes.UnknownEffect, "'" + code + "' adlı efekt bulunamadı.", Suggest.Hint(code, c.Effects.Codes, "geçerli efektler"), path);
            return null;
        }

        /// <summary>Eksiksiz parametre nesnesi: verilen değerler doğrulanır; eksikler existing'den, o da yoksa efektin varsayılanından gelir. Sıra efektteki sıradır.</summary>
        private static JObject ResolveParams(CommandContext c, EffectDescriptor desc, JObject given, JObject existing, string path)
        {
            var coerced = new Dictionary<string, JToken>();
            if (given != null)
                foreach (JProperty prop in given.Properties())
                {
                    EffectParam param = desc.Params.FirstOrDefault(x => x.Name == prop.Name);
                    if (param == null)
                    {
                        c.Err(ErrorCodes.UnknownParam, "'" + desc.Meta.Code + "' efektinde '" + prop.Name + "' adlı parametre yok.",
                            Suggest.Hint(prop.Name, desc.Params.Select(x => x.Name), "geçerli parametreler"), path + "." + prop.Name);
                        continue;
                    }
                    JToken v = CoerceParam(c, param, prop.Value, path + "." + prop.Name);
                    if (v != null) coerced[prop.Name] = v;
                }

            var result = new JObject();
            foreach (EffectParam param in desc.Params)
            {
                JToken v;
                if (coerced.TryGetValue(param.Name, out v)) result[param.Name] = v;
                else if (existing != null && existing[param.Name] != null) result[param.Name] = existing[param.Name].DeepClone();
                else if (param.Type == "color") result[param.Name] = new JValue(param.DefaultColor.ToUpperInvariant());
                else result[param.Name] = Suggest.NumToken(param.Default);
            }
            return result;
        }

        /// <summary>Parametre değerini doğrular ve belge biçimine çevirir (sayı ya da büyük harf "#RRGGBB"). Hata varsa null.</summary>
        private static JToken CoerceParam(CommandContext c, EffectParam param, JToken value, string path)
        {
            if (param.Type == "color")
            {
                if (value == null || value.Type != JTokenType.String)
                {
                    c.Err(ErrorCodes.BadType, "'" + param.Name + "' bir renk olmalı (metin), verilen " + Show(value) + ".", "renk \"#RRGGBB\" biçiminde olmalı, ör. \"#FFE0A0\"", path);
                    return null;
                }
                string s = (string)value;
                if (!ColorRegex.IsMatch(s))
                {
                    c.Err(ErrorCodes.InvalidColor, "'" + s + "' geçerli bir renk değil.", "renk \"#RRGGBB\" biçiminde olmalı (6 onaltılık hane), ör. \"#FFE0A0\"", path);
                    return null;
                }
                return new JValue(s.ToUpperInvariant());
            }

            if (value == null || (value.Type != JTokenType.Integer && value.Type != JTokenType.Float))
            {
                c.Err(ErrorCodes.BadType, "'" + param.Name + "' sayı olmalı, verilen " + Show(value) + ".",
                    "geçerli aralık " + RangeText(param), path);
                return null;
            }
            double v = Suggest.ToDouble(value);
            if (v < param.Min || v > param.Max)
            {
                c.Err(ErrorCodes.OutOfRange, "'" + param.Name + "' " + Suggest.Num(param.Min) + ".." + Suggest.Num(param.Max) + " aralığında olmalı, verilen " + Suggest.Num(v) + ".",
                    "geçerli aralık " + RangeText(param), path);
                return null;
            }
            return Suggest.NumToken(v);
        }

        private static string RangeText(EffectParam p)
        {
            return Suggest.Num(p.Min) + ".." + Suggest.Num(p.Max) + (p.Unit != null ? ", birim " + p.Unit : "");
        }

        /// <summary>Zarf: base'in üstüne verilen alanlar yazılır, toplam 1..60000 ms denetlenir. Hata varsa null.</summary>
        private static EnvelopeData ResolveEnvelope(CommandContext c, EnvelopeData baseEnv, JObject given, string path)
        {
            EnvelopeData env = baseEnv.Clone();
            if (given != null)
            {
                if (given["attackMs"] != null) env.AttackMs = (int)CommandContext.Long(given, "attackMs");
                if (given["holdMs"] != null) env.HoldMs = (int)CommandContext.Long(given, "holdMs");
                if (given["decayMs"] != null) env.DecayMs = (int)CommandContext.Long(given, "decayMs");
                if (given["curve"] != null) env.Curve = (string)given["curve"];
            }
            long total = env.TotalMs;
            if (total < 1 || total > 60000)
            {
                c.Err(ErrorCodes.OutOfRange, "Zarf süresi (attackMs + holdMs + decayMs) 1..60000 ms olmalı, verilen " + total + ".",
                    "geçerli aralık 1..60000 ms; toplam süre efektin ne kadar yaşadığını belirler", path);
                return null;
            }
            return env;
        }

        private static EnvelopeData ToData(EnvelopeSpec s)
        {
            return new EnvelopeData { AttackMs = s.AttackMs, HoldMs = s.HoldMs, DecayMs = s.DecayMs, Curve = s.Curve };
        }

        private static bool CheckInsideMedia(CommandContext c, long ms, string path, string name)
        {
            MediaRef m = c.Doc.Media;
            if (m == null || ms < m.DurationMs) return true;
            c.Err(ErrorCodes.OutOfRange, "'" + name + "' medya süresinden (" + m.DurationMs + " ms) küçük olmalı, verilen " + ms + ".",
                "geçerli aralık 0.." + (m.DurationMs - 1), path);
            return false;
        }

        private static void ItemNotFound(CommandContext c, string id, string path)
        {
            c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli efekt öğesi bulunamadı.",
                Suggest.Hint(id, c.Doc.AllItems().Select(i => i.Id), "mevcut efekt öğeleri"), path);
        }

        private static string LabelOrNull(string s)
        {
            return string.IsNullOrEmpty(s) ? null : s;
        }

        private static string Show(JToken v)
        {
            return v == null ? "(yok)" : v.ToString(Newtonsoft.Json.Formatting.None);
        }
    }
}
