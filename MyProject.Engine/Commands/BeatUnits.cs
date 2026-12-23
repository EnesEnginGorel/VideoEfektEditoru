using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MyProject.Engine.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G84 VURUŞ BİRİMİ: komut argümanlarında zaman, tamsayı ms yerine müziğe göre de yazılabilir.
    ///   an   : "beat:3.5" (0 = zaman çizgisinde duyulan ilk vuruş; 3.5 = 3. ile 4. vuruşun ortası), "bar:4" (4. ölçü başı, 0 tabanlı)
    ///   süre : "beats:2" (verilen ana denk gelen vuruş aralığının 2 katı)
    ///   müzik birden çoksa sonuna klip: "beat:3.5@cl_4"
    /// Çeviri YALNIZ burada ve komut çalışmadan önce yapılır (<see cref="EditorSession"/>): komut gövdeleri ve belge yalnız tamsayı ms görür,
    /// yani müzik sonradan kaydırılırsa öğe yerinde kalır. Hiç metin verilmemişse argümanlara dokunulmaz.
    /// Vuruşlar <see cref="ProjectAnalysis.BeatsInProject"/>'ten gelir (klibin yeri, kırpması, hızı orada hesaplanır); analiz yalnız önbellekten okunur.
    /// </summary>
    internal static class BeatUnits
    {
        /// <summary>Geçmiş satırında gösterilecek not: "vuruş 32", "ölçü 4", "2 vuruş".</summary>
        internal sealed class Note
        {
            public MessageText Text;
            /// <summary>Yalnız an için: argümana yazılan ms (klip/öğe içi olabilir) ve zaman çizgisindeki karşılığı.</summary>
            public long? LocalMs;
            public long? ProjectMs;
        }

        internal sealed class Resolution
        {
            /// <summary>Komuta gidecek argümanlar (çeviri yoksa verilen nesnenin kendisi).</summary>
            public JObject Args;
            public readonly List<Note> Notes = new List<Note>();
        }

        // ---------------------------------------------------------------- Tablo: hangi argüman ne kabul eder

        private static readonly string[] EnvelopeMs = { "envelope.attackMs", "envelope.holdMs", "envelope.decayMs" };

        /// <summary>AN argümanları (sırayla çevrilir).</summary>
        private static readonly Dictionary<string, string[]> Instants = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "addEffect", new[] { "startMs" } },
            { "setItem", new[] { "startMs" } },
            { "placePack", new[] { "atMs" } },
            { "placeCombo", new[] { "atMs" } },
            { "addMarker", new[] { "atMs" } },
            { "addClip", new[] { "startMs" } },
            { "moveClip", new[] { "startMs" } },
            { "splitAt", new[] { "atMs" } },
            { "setKeyframe", new[] { "tMs" } },
            { "setKeyframes", new[] { "keys[].tMs" } },
            { "removeKeyframe", new[] { "tMs" } },
            { "moveKeyframe", new[] { "fromMs", "toMs" } },
            { "addText", new[] { "startMs", "words[].startMs" } },
            { "setText", new[] { "startMs" } },
            { "setWord", new[] { "startMs" } },
            { "addGenerator", new[] { "startMs" } },
            { "addSfx", new[] { "atMs" } },
            { "addMusic", new[] { "atMs" } },
            { "hitFrame", new[] { "atMs" } },
            { "freezeFrame", new[] { "atMs" } },
            { "addTransition", new[] { "atMs" } },
            { "applySpeedRamp", new[] { "fromMs", "toMs" } },
            { "placeOnBeats", new[] { "fromMs", "toMs" } },
            { "placeSfxOnCuts", new[] { "fromMs", "toMs" } },
            { "placeTransitionsOnBeats", new[] { "fromMs", "toMs" } }
        };

        /// <summary>SÜRE argümanları (anlardan SONRA çevrilir: hesap anı çoğu kez o anlardan biridir).</summary>
        private static readonly Dictionary<string, string[]> Durations = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "addEffect", new[] { "durationMs" }.Concat(EnvelopeMs).ToArray() },
            { "setItem", new[] { "durationMs" }.Concat(EnvelopeMs).ToArray() },
            { "placePack", new[] { "items[].offsetMs" }.Concat(EnvelopeMs.Select(e => "items[]." + e)).ToArray() },
            { "addClip", new[] { "durationMs" } },
            { "trimClip", new[] { "durationMs" } },
            { "setClip", new[] { "fadeInMs", "fadeOutMs" } },
            { "addText", new[] { "durationMs", "words[].durationMs" } },
            { "setText", new[] { "durationMs" } },
            { "setWord", new[] { "durationMs" } },
            { "applyAnimation", new[] { "durationMs" } },
            { "addGenerator", new[] { "durationMs" } },
            { "addSfx", new[] { "params.durationMs" } },
            { "addMusic", new[] { "durationMs" } },
            { "hitFrame", new[] { "freezeMs" } },
            { "freezeFrame", new[] { "durationMs" } },
            { "addTransition", new[] { "durationMs" } },
            { "setTransition", new[] { "durationMs" } }
        };

        private static readonly MessageText SourceTime = Msg.T("engine.beat.sourceTimeArgument", "bu, medya dosyasının içindeki (kaynak) zamandır; zaman çizgisindeki bir an değildir");
        private static readonly MessageText PerBeat = Msg.T("engine.beat.perBeatArgument", "bu değer her vuruşa/olaya ayrı ayrı uygulanır; tek bir ana bağlı değildir");
        private static readonly MessageText Tolerance = Msg.T("engine.beat.toleranceArgument", "bu bir eşik/tolerans değeridir; bir ana bağlı değildir");
        private static readonly MessageText Shift = Msg.T("engine.beat.shiftArgument", "bu bir kaydırma miktarıdır; tek bir ana bağlı değildir");
        private static readonly MessageText MediaDuration = Msg.T("engine.beat.mediaOwnDuration", "bu, medya dosyasının kendi süresidir");

        /// <summary>Vuruş birimi KABUL ETMEYEN ms argümanları: metin gelirse nedeni söylenir.</summary>
        private static readonly Dictionary<string, Dictionary<string, MessageText>> Unsupported = new Dictionary<string, Dictionary<string, MessageText>>(StringComparer.Ordinal)
        {
            { "addClip", new Dictionary<string, MessageText> { { "inMs", SourceTime }, { "outMs", SourceTime }, { "freezeAtMs", SourceTime } } },
            { "trimClip", new Dictionary<string, MessageText> { { "inMs", SourceTime }, { "outMs", SourceTime } } },
            { "setMedia", new Dictionary<string, MessageText> { { "durationMs", MediaDuration } } },
            { "addMedia", new Dictionary<string, MessageText> { { "durationMs", MediaDuration } } },
            { "setTempo", new Dictionary<string, MessageText> { { "firstBeatMs", SourceTime } } },   // G99: vuruşu tanımlayan değer vuruşla yazılamaz
            { "placeOnBeats", new Dictionary<string, MessageText> { { "offsetMs", PerBeat } } },
            { "moveToLayer", new Dictionary<string, MessageText> { { "deltaMs", Shift } } },
            { "placeSfxOnCuts", new Dictionary<string, MessageText> { { "offsetMs", PerBeat } } },
            { "placeTransitionsOnBeats", new Dictionary<string, MessageText> { { "durationMs", PerBeat } } },
            { "setTransitionAll", new Dictionary<string, MessageText> { { "durationMs", PerBeat } } },
            { "alignToBeats", new Dictionary<string, MessageText> { { "maxShiftMs", Tolerance } } },
            { "snapCutsToBeats", new Dictionary<string, MessageText> { { "maxShiftMs", Tolerance } } },
            { "cutSilences", new Dictionary<string, MessageText> { { "minMs", Tolerance }, { "paddingMs", Tolerance } } },
            { "setModulator", new Dictionary<string, MessageText> { { "beat.decayMs", PerBeat }, { "level.smoothMs", Tolerance } } }
        };

        // ---------------------------------------------------------------- Çözme

        /// <summary>
        /// args içindeki vuruş metinlerini tamsayı ms'ye çevirir. Hata varsa errors'a yazar ve false döner. Metin yoksa res.Args = args (kopya bile yok).
        /// </summary>
        public static bool Resolve(ProjectDocument doc, string command, JObject args, string argsPath,
            List<EngineError> errors, WarningList warnings, out Resolution res)
        {
            res = new Resolution { Args = args };
            string[] instants, durations;
            Dictionary<string, MessageText> unsupported;
            Instants.TryGetValue(command, out instants);
            Durations.TryGetValue(command, out durations);
            Unsupported.TryGetValue(command, out unsupported);

            var paths = (instants ?? new string[0]).Concat(durations ?? new string[0]).Concat(unsupported != null ? unsupported.Keys : Enumerable.Empty<string>());
            if (!paths.Any(path => Leaves(args, path).Any(l => LooksLikeBeat(l.Value)))) return true;

            int before = errors.Count;
            var clone = (JObject)args.DeepClone();
            var ctx = new Ctx { Doc = doc, Command = command, Args = clone, ArgsPath = argsPath, Errors = errors, Warnings = warnings, Res = res };

            if (unsupported != null)
                foreach (var u in unsupported)
                    foreach (Leaf l in Leaves(clone, u.Key))
                        if (LooksLikeBeat(l.Value))
                            errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.beat.doesNotAcceptBeatUnits", "'{0}' vuruş birimi kabul etmiyor: {1}.", u.Key, u.Value),
                                Msg.T("engine.beat.giveAWholeNumberInMs", "ms olarak tamsayı verin"), argsPath + "." + l.Path));
            if (errors.Count > before) return false;

            if (instants != null)
                foreach (string path in instants)
                    foreach (Leaf l in Leaves(clone, path))
                        if (LooksLikeBeat(l.Value)) ctx.Instant(l);
            if (errors.Count > before) return false;

            if (durations != null)
                foreach (string path in durations)
                    foreach (Leaf l in Leaves(clone, path))
                        if (LooksLikeBeat(l.Value)) ctx.Duration(l);
            if (errors.Count > before) return false;

            res.Args = clone;
            return true;
        }

        /// <summary>Metin vuruş yazımı DENEMESİ mi: "x:y" ya da beat/bar ile başlayan. "3000" gibi metinler eskisi gibi tür hatası alır.</summary>
        private static bool LooksLikeBeat(JToken t)
        {
            if (t == null || t.Type != JTokenType.String) return false;
            string s = ((string)t).Trim().ToLowerInvariant();
            return s.IndexOf(':') >= 0 || s.StartsWith("beat", StringComparison.Ordinal) || s.StartsWith("bar", StringComparison.Ordinal);
        }

        // ---------------------------------------------------------------- Yol gezme ("envelope.attackMs", "items[].offsetMs")

        private sealed class Leaf
        {
            public JObject Owner;
            public string Name;
            /// <summary>"items[1].envelope.attackMs" (hata yolu ve dizi sırası için).</summary>
            public string Path;
            /// <summary>Tablodaki yol: "items[].envelope.attackMs".</summary>
            public string Pattern;
            /// <summary>Yol dizi içeriyorsa öğenin sırası, değilse -1.</summary>
            public int Index;
            public JToken Value { get { return Owner[Name]; } }
        }

        private static List<Leaf> Leaves(JObject args, string pattern)
        {
            var list = new List<Leaf>();
            Walk(args, pattern.Split('.'), 0, "", -1, pattern, list);
            return list;
        }

        private static void Walk(JObject o, string[] parts, int i, string prefix, int index, string pattern, List<Leaf> list)
        {
            string part = parts[i];
            if (i == parts.Length - 1)
            {
                if (o[part] != null) list.Add(new Leaf { Owner = o, Name = part, Path = prefix + part, Pattern = pattern, Index = index });
                return;
            }
            if (part.EndsWith("[]", StringComparison.Ordinal))
            {
                string name = part.Substring(0, part.Length - 2);
                var arr = o[name] as JArray;
                if (arr == null) return;
                for (int k = 0; k < arr.Count; k++)
                {
                    var child = arr[k] as JObject;
                    if (child != null) Walk(child, parts, i + 1, prefix + name + "[" + k + "].", k, pattern, list);
                }
                return;
            }
            var next = o[part] as JObject;
            if (next != null) Walk(next, parts, i + 1, prefix + part + ".", index, pattern, list);
        }

        // ---------------------------------------------------------------- Bir komutun çevirisi

        /// <summary>Öğenin zaman çizgisindeki yeri.</summary>
        private struct Span
        {
            public long Start;
            public long End;
        }

        private sealed class Ctx
        {
            public ProjectDocument Doc;
            public string Command;
            public JObject Args;
            public string ArgsPath;
            public List<EngineError> Errors;
            public WarningList Warnings;
            public Resolution Res;

            private List<AnalyzedMedia> _analyses;
            private readonly Dictionary<string, List<ProjectBeat>> _beats = new Dictionary<string, List<ProjectBeat>>(StringComparer.Ordinal);

            private void Fail(string code, MessageText message, MessageText hint, Leaf l)
            {
                Errors.Add(new EngineError(code, message, hint, ArgsPath + "." + l.Path));
            }

            // ---------------- an

            public void Instant(Leaf l)
            {
                string text = (string)l.Value;
                string unit, clipId;
                double n;
                if (!Parse(l, text, false, out unit, out n, out clipId)) return;

                long? baseMs = BaseMs(l);
                if (!baseMs.HasValue) return;
                List<ProjectBeat> beats = Beats(clipId, l);
                if (beats == null) return;

                double at;
                if (unit == "bar")
                {
                    List<ProjectBeat> downs = beats.Where(b => b.Downbeat).ToList();
                    int k = n > int.MaxValue ? int.MaxValue : (int)n;
                    if (k >= downs.Count)
                    {
                        Fail(ErrorCodes.OutOfRange, Msg.T("engine.beat.theMusicHasDownbeatsThereIs", "\"{0}\": müzikte {1} ölçü başı bulundu, {2}. ölçü yok.", text, downs.Count, k),
                            downs.Count == 0 ? Msg.T("engine.beat.useBeatN", "beat:n kullanın") : Msg.T("engine.beat.validBarRange", "geçerli aralık bar:0..bar:{0} (son ölçü başı {1} ms)", downs.Count - 1, downs[downs.Count - 1].AtMs), l);
                        return;
                    }
                    at = downs[k].AtMs;
                }
                else
                {
                    int last = beats.Count - 1;
                    if (n > last)
                    {
                        Fail(ErrorCodes.OutOfRange, Msg.T("engine.beat.theLastBeatIsBeatMs", "\"{0}\": son vuruş beat:{1} ({2} ms); sonrası için vuruş uydurulmaz.", text, last, beats[last].AtMs),
                            Msg.T("engine.beat.validRangeBeat0BeatOr", "geçerli aralık beat:0..beat:{0} ya da ms verin", last), l);
                        return;
                    }
                    // İki komşu vuruş arasında doğrusal: beat:3.5 = 3. ile 4. vuruşun tam ortası
                    int i = (int)Math.Floor(n);
                    double frac = n - i;
                    at = frac <= 0 ? beats[i].AtMs : beats[i].AtMs + frac * (beats[i + 1].AtMs - beats[i].AtMs);
                }

                long project = (long)Math.Round(at, MidpointRounding.AwayFromZero);
                long local = project - baseMs.Value;
                if (local < 0)
                {
                    Fail(ErrorCodes.OutOfRange, Msg.T("engine.beat.isMsOnTheTimelineBefore", "\"{0}\" zaman çizgisinde {1} ms: öğenin/klibin başından ({2} ms) önce.", text, project, baseMs.Value),
                        Msg.T("engine.beat.thisArgumentIsConvertedRelativeTo", "bu argüman öğenin başına göre çevrilir; öğe başladıktan sonraki bir vuruş seçin"), l);
                    return;
                }
                l.Owner[l.Name] = local;
                Res.Notes.Add(new Note { Text = unit == "bar" ? Msg.T("engine.history.bar", "ölçü {0}", Msg.Dec(n, "0.###")) : Msg.T("engine.history.beat", "vuruş {0}", Msg.Dec(n, "0.###")), LocalMs = local, ProjectMs = project });
            }

            /// <summary>An argümanı neye göre sayılıyor: 0 = zaman çizgisi; öğe/klip içiyse onun başı.</summary>
            private long? BaseMs(Leaf l)
            {
                switch (Command)
                {
                    case "addEffect":
                        if (Args["clip"] == null) return 0;
                        return ClipSpan(Str("clip"), l, out Span c) ? c.Start : (long?)null;
                    case "setItem":
                        ClipItem owner = OwnerClip(Str("id"));
                        return owner != null ? owner.StartMs : 0;
                    case "setKeyframe":
                    case "setKeyframes":
                    case "removeKeyframe":
                    case "moveKeyframe":
                    case "setWord":
                        return ItemSpan(Str("id"), l, out Span s) ? s.Start : (long?)null;
                    case "addText":
                        if (l.Pattern != "words[].startMs") return 0;
                        long? start = Num("startMs");
                        if (!start.HasValue) NoAnchor(l, Msg.T("engine.beat.textHasNoStart", "yazının startMs'i yok"));
                        return start;
                    default:
                        return 0;
                }
            }

            // ---------------- süre

            public void Duration(Leaf l)
            {
                string text = (string)l.Value;
                string unit, clipId;
                double n;
                if (!Parse(l, text, true, out unit, out n, out clipId)) return;

                long? anchor = Anchor(l);
                if (!anchor.HasValue) return;
                List<ProjectBeat> beats = Beats(clipId, l);
                if (beats == null) return;

                // O ana en yakın vuruş aralığı (yalnız aynı klibin komşu vuruşları; iki klip arasındaki boşluk "aralık" sayılmaz)
                long at = anchor.Value, best = -1, bestDistance = long.MaxValue;
                for (int i = 0; i + 1 < beats.Count; i++)
                {
                    long a = beats[i].AtMs, b = beats[i + 1].AtMs;
                    if (beats[i].ClipId != beats[i + 1].ClipId || b <= a) continue;
                    long distance = at < a ? a - at : at >= b ? at - b + 1 : 0;
                    if (distance < bestDistance) { bestDistance = distance; best = b - a; }
                }
                // En çok iki aralık öteden ölçülür (parçanın sonu/başı son bulunan vuruşun biraz ötesindedir); daha uzakta tempo uydurulmaz
                if (best < 0 || bestDistance > 2 * best)
                {
                    Fail(ErrorCodes.OutOfRange, Msg.T("engine.beat.thereIsNoMusicBeatAround", "\"{0}\": {1} ms anının çevresinde müzik vuruşu yok, vuruş aralığı ölçülemiyor.", text, at),
                        Msg.T("engine.beat.useItForAMomentWhere", "müziğin çaldığı bir an için kullanın (vuruşlar {0}–{1} ms) ya da ms verin", beats[0].AtMs, beats[beats.Count - 1].AtMs), l);
                    return;
                }
                long ms = (long)Math.Round(Math.Min(n * best, int.MaxValue), MidpointRounding.AwayFromZero);
                l.Owner[l.Name] = ms;
                Res.Notes.Add(new Note { Text = Msg.T("engine.history.beatCount", "{0} vuruş", Msg.Dec(n, "0.###")) });
            }

            /// <summary>Sürenin ölçüleceği an (zaman çizgisinde ms); belirlenemiyorsa hata yazıp null.</summary>
            private long? Anchor(Leaf l)
            {
                Span s;
                switch (Command)
                {
                    case "addEffect":
                    {
                        long offset = 0;
                        if (Args["clip"] != null) { if (!ClipSpan(Str("clip"), l, out s)) return null; offset = s.Start; }
                        return Need("startMs", l, offset);
                    }
                    case "setItem":
                    {
                        if (!ItemSpan(Str("id"), l, out s)) return null;
                        ClipItem owner = OwnerClip(Str("id"));
                        long? given = Num("startMs");
                        return given.HasValue ? given.Value + (owner != null ? owner.StartMs : 0) : s.Start;
                    }
                    case "placePack":
                    {
                        long? at = Need("atMs", l, 0);
                        if (!at.HasValue || l.Name == "offsetMs") return at;
                        var item = ((JArray)Args["items"])[l.Index] as JObject;
                        return at.Value + (Number(item["offsetMs"]) ?? 0);
                    }
                    case "addClip":
                    case "addGenerator":
                        return Need("startMs", l, 0);
                    case "addText":
                    {
                        long? start = Need("startMs", l, 0);
                        if (!start.HasValue || l.Pattern != "words[].durationMs") return start;
                        var word = ((JArray)Args["words"])[l.Index] as JObject;
                        return start.Value + (Number(word["startMs"]) ?? 0);
                    }
                    case "setText":
                        return Num("startMs") ?? (ItemSpan(Str("id"), l, out s) ? s.Start : (long?)null);
                    case "trimClip":
                        return ItemSpan(Str("id"), l, out s) ? s.Start : (long?)null;
                    case "setClip":
                        if (!ItemSpan(Str("id"), l, out s)) return null;
                        return l.Name == "fadeOutMs" ? s.End : s.Start;
                    case "setWord":
                    {
                        if (!ItemSpan(Str("id"), l, out s)) return null;
                        long? given = Num("startMs");
                        if (!given.HasValue)
                        {
                            TextItem x = Doc.FindText(Str("id"));
                            long? index = Num("index");
                            if (x != null && x.Words != null && index.HasValue && index.Value >= 0 && index.Value < x.Words.Count) given = x.Words[(int)index.Value].StartMs;
                        }
                        if (!given.HasValue) { NoAnchor(l, Msg.T("engine.beat.indexPointsToNoWord", "'index' geçerli bir kelime göstermiyor")); return null; }
                        return s.Start + given.Value;
                    }
                    case "applyAnimation":
                        if (!ItemSpan(Str("id"), l, out s)) return null;
                        return Str("kind") == "out" ? s.End : s.Start;   // çıkış animasyonu öğenin sonundadır
                    case "addSfx":
                    case "addMusic":
                    case "hitFrame":
                    case "freezeFrame":
                        return Need("atMs", l, 0);
                    case "addTransition":
                    {
                        if (Args["atMs"] != null) return Need("atMs", l, 0);
                        if (Args["fromClip"] != null) return ClipSpan(Str("fromClip"), l, out s) ? s.End : (long?)null;
                        if (Args["toClip"] != null) return ClipSpan(Str("toClip"), l, out s) ? s.Start : (long?)null;
                        NoAnchor(l, Msg.T("engine.beat.transitionPlaceMissing", "geçişin yeri (fromClip/toClip ya da atMs) verilmemiş"));
                        return null;
                    }
                    case "setTransition":
                    {
                        string id = Str("id");
                        TransitionItem tr = Doc.Tracks.SelectMany(t => t.Transitions).FirstOrDefault(t => t.Id == id);
                        if (tr == null)
                        {
                            Fail(ErrorCodes.NotFound, Msg.T("engine.beat.noTransitionWithId", "'{0}' kimlikli geçiş bulunamadı.", id),
                                Suggest.Hint(id, Doc.Tracks.SelectMany(t => t.Transitions).Select(t => t.Id), Msg.T("engine.label.existingTransitions", "mevcut geçişler")), l);
                            return null;
                        }
                        return ClipSpan(tr.FromClip, l, out s) ? s.End : (long?)null;   // kesme anı = çıkan klibin sonu
                    }
                    default:
                        NoAnchor(l, Msg.T("engine.beat.durationNotTiedToAMoment", "bu komutta süre bir ana bağlı değil"));
                        return null;
                }
            }

            private void NoAnchor(Leaf l, MessageText why)
            {
                Fail(ErrorCodes.InvalidValue, Msg.T("engine.beat.itIsUnclearWhichMomentThe", "\"{0}\": sürenin hangi ana göre hesaplanacağı belli değil ({1}).", (string)l.Value, why),
                    Msg.T("engine.beat.giveTheMomentTooEG", "anı da verin (ör. startMs) ya da süreyi ms yazın"), l);
            }

            private long? Need(string name, Leaf l, long offset)
            {
                long? v = Num(name);
                if (!v.HasValue) { NoAnchor(l, Msg.T("engine.beat.argumentNotGiven", "'{0}' verilmemiş", name)); return null; }
                return v.Value + offset;
            }

            private long? Num(string name) { return Number(Args[name]); }

            private static long? Number(JToken t)
            {
                if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return null;
                return (long)Math.Round((double)t);
            }

            private string Str(string name)
            {
                JToken t = Args[name];
                return t != null && t.Type == JTokenType.String ? (string)t : null;
            }

            // ---------------- öğe yerleri

            /// <summary>Efekt öğesi bir klibe bağlıysa (klip efekti ya da üretici) o klip.</summary>
            private ClipItem OwnerClip(string effectId)
            {
                foreach (Track t in Doc.Tracks)
                    foreach (ClipItem c in t.Clips)
                        if ((c.Generator != null && c.Generator.Id == effectId) || (c.Effects != null && c.Effects.Any(e => e.Id == effectId))) return c;
                return null;
            }

            private bool ClipSpan(string id, Leaf l, out Span span)
            {
                span = new Span();
                ClipItem c = id != null ? Doc.FindClip(id) : null;
                if (c == null)
                {
                    Fail(ErrorCodes.NotFound, Msg.T("engine.beat.noClipWithId", "'{0}' kimlikli klip bulunamadı.", id), Suggest.Hint(id ?? "", Doc.Tracks.SelectMany(t => t.Clips).Select(x => x.Id), Msg.T("engine.label.existingClips", "mevcut klipler")), l);
                    return false;
                }
                span = new Span { Start = c.StartMs, End = Timeline.ClipEndMs(c) };
                return true;
            }

            private bool ItemSpan(string id, Leaf l, out Span span)
            {
                span = new Span();
                if (id == CameraData.Id) return true;   // kamera anahtarları proje başından
                if (id != null)
                {
                    EffectItem fx = Doc.FindItem(id);
                    if (fx != null)
                    {
                        ClipItem owner = OwnerClip(id);
                        long start = owner == null ? fx.StartMs : owner.StartMs + (owner.Generator == fx ? 0 : fx.StartMs);
                        long end = owner != null && owner.Generator == fx ? Timeline.ClipEndMs(owner) : start + fx.Envelope.TotalMs;
                        span = new Span { Start = start, End = end };
                        return true;
                    }
                    ClipItem c = Doc.FindClip(id);
                    if (c != null) { span = new Span { Start = c.StartMs, End = Timeline.ClipEndMs(c) }; return true; }
                    TextItem x = Doc.FindText(id);
                    if (x != null) { span = new Span { Start = x.StartMs, End = x.StartMs + x.DurationMs }; return true; }
                }
                var ids = Doc.AllEffectItems().Select(i => i.Id).Concat(Doc.Tracks.SelectMany(t => t.Clips).Select(c => c.Id))
                    .Concat(Doc.Tracks.SelectMany(t => t.Texts).Select(t => t.Id));
                Fail(ErrorCodes.NotFound, Msg.T("engine.beat.noItemWithId", "'{0}' kimlikli öğe bulunamadı.", id), Suggest.Hint(id ?? "", ids, Msg.T("engine.label.existingItems", "mevcut öğeler")), l);
                return false;
            }

            // ---------------- yazım

            private static readonly Regex Syntax = new Regex(@"^\s*([a-zA-Z]+)\s*:\s*([^@]*?)\s*(?:@\s*(.*?))?\s*$", RegexOptions.CultureInvariant);

            private bool Parse(Leaf l, string text, bool duration, out string unit, out double n, out string clipId)
            {
                unit = null; n = 0; clipId = null;
                MessageText example = duration ? (MessageText)"\"beats:2\"" : Msg.T("engine.beat.instantExamples", "\"beat:3.5\", \"bar:4\" ya da \"beat:3.5@cl_4\"");
                Match m = Syntax.Match(text);
                if (!m.Success)
                {
                    Fail(ErrorCodes.InvalidValue, Msg.T("engine.beat.isNotBeatNotation", "\"{0}\" vuruş yazımı değil.", text), Msg.T("engine.beat.eGOrAWholeNumber", "örn. {0} (ya da ms olarak tamsayı)", example), l);
                    return false;
                }
                unit = m.Groups[1].Value.ToLowerInvariant();
                string number = m.Groups[2].Value;
                clipId = m.Groups[3].Success ? m.Groups[3].Value : null;

                bool instantUnit = unit == "beat" || unit == "bar";
                if (duration ? unit != "beats" : !instantUnit)
                {
                    MessageText why = duration && instantUnit ? Msg.T("engine.beat.isAMomentUnit", "'{0}' bir AN birimidir; süre için beats:n yazın", unit)
                        : !duration && unit == "beats" ? Msg.T("engine.beat.beatsIsADurationUnit", "'beats' bir SÜRE birimidir; an için beat:n yazın")
                        : Msg.T("engine.beat.unknownTimeUnit", "bilinmeyen zaman birimi '{0}'", unit);
                    string[] valid = duration ? new[] { "beats" } : new[] { "beat", "bar" };
                    string near = Suggest.Closest(unit, valid) ?? valid[0];
                    Fail(ErrorCodes.InvalidValue, Msg.T("engine.beat.text", "\"{0}\": {1}.", text, why), Msg.T("engine.beat.didYouMeanExample", "bunu mu demek istediniz: \"{0}:{1}\"? Örnek: {2}", near, number, example), l);
                    return false;
                }
                if (number.IndexOf(',') >= 0)
                {
                    Fail(ErrorCodes.InvalidValue, Msg.T("engine.beat.useADotAsTheDecimal", "\"{0}\": ondalık ayırıcı nokta olmalı.", text), Msg.T("engine.beat.didYouMeanValue", "bunu mu demek istediniz: \"{0}:{1}\"?", unit, number.Replace(',', '.')), l);
                    return false;
                }
                if (!double.TryParse(number, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)
                    || double.IsNaN(n) || double.IsInfinity(n))
                {
                    Fail(ErrorCodes.InvalidValue, Msg.T("engine.beat.mustBeFollowedByANumber", "\"{0}\": '{1}:' ardından sayı gelmeli.", text, unit), Msg.T("engine.beat.eG", "örn. {0}", example), l);
                    return false;
                }
                if (n < 0)
                {
                    Fail(ErrorCodes.OutOfRange, Msg.T("engine.beat.theBeatCountCannotBeNegative", "\"{0}\": vuruş sayısı negatif olamaz.", text), duration ? Msg.T("engine.beat.beatsZeroOrMore", "beats:0 ya da büyük") : Msg.T("engine.beat.firstBeatIsZero", "ilk vuruş {0}:0", unit), l);
                    return false;
                }
                if (unit == "bar" && n != Math.Floor(n))
                {
                    Fail(ErrorCodes.InvalidValue, Msg.T("engine.beat.theBarNumberMustBeA", "\"{0}\": ölçü numarası tam sayı olmalı.", text), Msg.T("engine.beat.forAPositionInsideABar", "ölçü içindeki bir yer için beat:n kullanın (örn. beat:6.5)"), l);
                    return false;
                }
                if (clipId != null && clipId.Length == 0)
                {
                    Fail(ErrorCodes.InvalidValue, Msg.T("engine.beat.mustBeFollowedByAClip", "\"{0}\": '@' ardından klip kimliği gelmeli.", text), Msg.T("engine.beat.eGCl4", "örn. {0}:{1}@cl_4", unit, number), l);
                    return false;
                }
                return true;
            }

            // ---------------- müzik

            /// <summary>Kullanılacak vuruş listesi (zaman çizgisinde, sıralı, boş değil); bulunamazsa hata yazıp null.</summary>
            private List<ProjectBeat> Beats(string clipId, Leaf l)
            {
                List<ProjectBeat> cached;
                string key = clipId ?? "";
                if (_beats.TryGetValue(key, out cached)) return cached;
                if (_analyses == null) _analyses = AnalysisAccess.Cached(Doc);

                if (_analyses.All(a => a.Analysis == null))
                {
                    List<MessageText> broken = _analyses.Where(a => a.Error != null).Select(a => a.ErrorText).ToList();
                    if (_analyses.Count == 0)
                        Fail(AnalysisAccess.MissingCode, Msg.T("engine.beat.theProjectHasNoMusicAudio", "Vuruş birimi için projede müzik (ses/video medyası) yok."), Msg.T("engine.beat.firstAddTheMusicWithAddmedia", "önce addMedia + addClip ile müziği ekleyin, sonra analiz edin"), l);
                    else if (broken.Count == _analyses.Count)
                        Fail(ErrorCodes.NotFound, Msg.T("engine.beat.couldNotReadTheMediaFor", "Vuruş birimi için medya okunamadı: {0}", Msg.Join(" ", broken)), Msg.T("engine.beat.putTheMissingFileBack", "eksik dosyayı geri koyun"), l);
                    else
                        Fail(AnalysisAccess.MissingCode, AnalysisAccess.MissingText, AnalysisAccess.AnalyzeHintText, l);
                    return null;
                }

                List<ProjectBeat> beats;
                AnalyzedMedia source;
                if (clipId != null)
                {
                    Track track;
                    ClipItem clip = Doc.FindClip(clipId, out track);
                    if (clip == null)
                    {
                        Fail(ErrorCodes.NotFound, Msg.T("engine.beat.noClipWithId", "'{0}' kimlikli klip bulunamadı.", clipId), MusicClips(), l);
                        return null;
                    }
                    source = _analyses.FirstOrDefault(a => a.Media.Id == clip.Media);
                    if (source == null)
                    {
                        Fail(ErrorCodes.InvalidValue, Msg.T("engine.beat.clipHasNoAudioImageOr", "'{0}' klibinde ses yok (görüntü ya da üretici klibi).", clipId), MusicClips(), l);
                        return null;
                    }
                    if (source.Analysis == null)
                    {
                        Fail(AnalysisAccess.MissingCode, Msg.T("engine.beat.theMediaOfClipHasNot", "'{0}' klibinin medyası ({1}) analiz edilmemiş.", clipId, clip.Media), source.ErrorText ?? AnalysisAccess.AnalyzeHintText, l);
                        return null;
                    }
                    beats = ProjectAnalysis.BeatsInProject(Doc, source, clip);
                    if (beats.Count == 0)
                    {
                        bool audible = ProjectAnalysis.IsAudible(Doc, track);
                        Fail(ErrorCodes.InvalidValue, audible ? Msg.T("engine.beat.noAudibleBeatInClip", "'{0}' klibinde duyulan vuruş yok.", clipId) : Msg.T("engine.beat.noAudibleBeatMutedTrack", "'{0}' klibinde duyulan vuruş yok (izi sessiz).", clipId),
                            audible ? MusicClips() : Msg.T("engine.beat.unmuteTheTrack", "izin sesini açın: setTrack {{\"id\":\"{0}\",\"muted\":false}}", track.Id), l);
                        return null;
                    }
                }
                else
                {
                    var found = _analyses.Where(a => a.Analysis != null)
                        .Select(a => new KeyValuePair<AnalyzedMedia, List<ProjectBeat>>(a, ProjectAnalysis.BeatsInProject(Doc, a)))
                        .Where(p => p.Value.Count > 0).ToList();
                    if (found.Count > 1)
                    {
                        // Videonun kendi konuşma sesi "müzik" sayılmasın: güvenilir vuruşu olan TEK medya varsa o
                        var strong = found.Where(p => p.Key.Analysis.Confidence >= MyProject.Video.Analysis.AudioAnalyzer.LowConfidence).ToList();
                        if (strong.Count == 1) found = strong;
                    }
                    if (found.Count == 0)
                    {
                        bool unanalyzed = _analyses.Any(a => a.Analysis == null && a.Error == null);
                        Fail(unanalyzed ? AnalysisAccess.MissingCode : ErrorCodes.InvalidValue, Msg.T("engine.beat.noClipOnTheTimelineHas", "Zaman çizgisinde vuruşu bulunan, sesi açık bir klip yok."),
                            unanalyzed ? AnalysisAccess.AnalyzeHintText : Msg.T("engine.beat.putTheMusicClipOnTheTimeline", "müzik klibini zaman çizgisine koyun (addClip) ve izinin sesini açın"), l);
                        return null;
                    }
                    if (found.Count > 1)
                    {
                        Fail(ErrorCodes.InvalidValue, Msg.T("engine.beat.theProjectHasMoreThanOne", "\"{0}\": projede birden çok müzik var; hangisinin vuruşu olduğu belirsiz.", (string)l.Value),
                            Msg.T("engine.beat.addTheClipAtTheEnd", "sonuna klip yazın, ör. \"{0}@{1}\". {2}", ((string)l.Value).Trim(), found[0].Value[0].ClipId, MusicClips()), l);
                        return null;
                    }
                    source = found[0].Key;
                    beats = found[0].Value;
                }

                if (source.Analysis.Confidence < MyProject.Video.Analysis.AudioAnalyzer.LowConfidence)
                {
                    MessageText warning = Msg.T("engine.beat.lowConfidenceCheckTheMoments", "Vuruş güveni düşük ({0}, {1}): anları kontrol edin.", source.Analysis.Confidence.ToString("0.00", CultureInfo.InvariantCulture), source.Media.Id);
                    if (!Warnings.Contains(warning)) Warnings.Add(warning);
                }
                _beats[key] = beats;
                return beats;
            }

            /// <summary>Hata ipucu: vuruşu olan klipler.</summary>
            private MessageText MusicClips()
            {
                var lines = new List<string>();
                foreach (AnalyzedMedia a in _analyses.Where(x => x.Analysis != null))
                    foreach (IGrouping<string, ProjectBeat> g in ProjectAnalysis.BeatsInProject(Doc, a).GroupBy(b => b.ClipId))
                        lines.Add(g.Key + " (" + a.Media.Id + " " + Path.GetFileName(a.Media.Path) + ", " + g.First().AtMs + "–" + g.Last().AtMs + " ms, "
                            + Math.Round(a.Analysis.Bpm).ToString(CultureInfo.InvariantCulture) + " BPM)");
                return lines.Count == 0 ? Msg.T("engine.beat.noClipHasBeats", "vuruşu olan klip yok") : Msg.T("engine.beat.clipsWithBeats", "vuruşlu klipler: {0}", string.Join("; ", lines));
            }
        }

        // ---------------------------------------------------------------- Yayınlanan şema

        private const string InstantHelp = " Vuruş birimi de olur: \"beat:3.5\" (0 = ilk vuruş, kesirli = arası), \"bar:4\" (ölçü başı); müzik birden çoksa \"beat:3.5@cl_4\".";
        private const string DurationHelp = " Vuruş birimi de olur: \"beats:2\" (o andaki vuruş aralığının 2 katı).";

        /// <summary>
        /// "vfxcli commands" ve MCP list_commands'ın gördüğü şema: vuruş kabul eden alanlar "integer ya da string" görünür.
        /// İç şema (doğrulamanın kullandığı) değişmez: doğrulama çeviriden SONRA yapılır, orada değer zaten tamsayıdır.
        /// </summary>
        public static JObject Publish(string command, JObject schema)
        {
            string[] instants, durations;
            Instants.TryGetValue(command, out instants);
            Durations.TryGetValue(command, out durations);
            if (instants == null && durations == null) return schema;

            var copy = (JObject)schema.DeepClone();
            foreach (string path in instants ?? new string[0]) Decorate(copy, path, InstantHelp);
            foreach (string path in durations ?? new string[0]) Decorate(copy, path, DurationHelp);
            return copy;
        }

        private static void Decorate(JObject schema, string pattern, string help)
        {
            JObject node = schema;
            foreach (string part in pattern.Split('.'))
            {
                bool array = part.EndsWith("[]", StringComparison.Ordinal);
                string name = array ? part.Substring(0, part.Length - 2) : part;
                var props = node["properties"] as JObject;
                var child = props != null ? props[name] as JObject : null;
                if (child == null) break;   // serbest nesne/dizi (params, words): notu üstüne yaz
                if (array && !(child["items"] is JObject))
                {
                    node = child;
                    break;
                }
                node = array ? (JObject)child["items"] : child;
            }
            string type = node["type"] != null && node["type"].Type == JTokenType.String ? (string)node["type"] : null;
            if (type == "integer") node["type"] = new JArray("integer", "string");
            string description = (string)node["description"] ?? "";
            string text = type == "integer" || node["type"] is JArray ? help : " '" + pattern + "':" + help;
            if (!description.Contains(text)) node["description"] = description + text;
        }
    }
}
