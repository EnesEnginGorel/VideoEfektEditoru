using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Editörün beyni: belgeyi YALNIZ adlı komutlarla değiştirir (form, komut satırı ve yapay zekâ aynı komutları gönderir).
    /// Geri al/yinele belge görüntüsüyle çalışır: her başarılı komuttan önce belgenin JSON kopyası geçmişe konur.
    ///
    /// THREAD-SAFE DEĞİLDİR: yalnız UI iş parçacığından (tek iş parçacığından) çağrılır. Render iş parçacığına
    /// <see cref="Snapshot"/> ile derin kopya verilir; paylaşılan değişebilir durum yoktur.
    /// </summary>
    public sealed class EditorSession
    {
        private const int HistoryLimit = 200;
        private const double CoalesceWindowMs = 1000.0;
        private const string GesturePrefix = "gesture|";

        private readonly IEffectSource _effects;
        private readonly Func<DateTime> _clock;
        private readonly Random _rng;
        private readonly List<string> _undo = new List<string>();
        private readonly List<string> _redo = new List<string>();
        // G64: _undo/_redo ile BİRE BİR paralel etiket listeleri (aynı sıra, aynı uzunluk; birlikte kırpılır/temizlenir)
        private readonly List<HistoryEntry> _undoLabels = new List<HistoryEntry>();
        private readonly List<HistoryEntry> _redoLabels = new List<HistoryEntry>();

        private ProjectDocument _doc;
        private long _revision;
        // Birleştirme: son komutun anahtarı ve zamanı (batch/undo/redo anahtarı sıfırlar)
        private string _lastKey;
        private DateTime _lastTime;

        public EditorSession(ProjectDocument doc, IEffectSource effects, Func<DateTime> clock = null, int? randomSeed = null)
        {
            if (doc == null) throw new ArgumentNullException("doc");
            if (effects == null) throw new ArgumentNullException("effects");
            _doc = doc;
            _effects = effects;
            _clock = clock ?? (() => DateTime.UtcNow);
            _rng = randomSeed.HasValue ? new Random(randomSeed.Value) : new Random();
        }

        /// <summary>Salt-okunur kullanın; değişiklik YALNIZ komutla. (Undo/redo belge nesnesini değiştirir: referansı saklamayın.)</summary>
        public ProjectDocument Document { get { return _doc; } }
        public long Revision { get { return _revision; } }
        public bool CanUndo { get { return _undo.Count > 0; } }
        public bool CanRedo { get { return _redo.Count > 0; } }

        public event EventHandler<DocumentChangedEventArgs> Changed;

        public ProjectDocument Snapshot()
        {
            return _doc.Clone();
        }

        public string DescribeProject()
        {
            return ProjectDescriber.Describe(_doc, _effects);
        }

        // ---------------------------------------------------------------- Komut çalıştırma

        public CommandResult Execute(string name, JObject args)
        {
            var result = new CommandResult();
            CommandDef def = CommandRegistry.Find(name);
            if (def == null)
            {
                UnknownCommand(result.Errors, name, "command");
                return Finish(result);
            }
            if (args == null) args = new JObject();

            string before = _doc.ToJson();
            ProjectDocument working = ProjectDocument.Parse(before).Document;
            if (!RunOne(working, def, args, "args", result)) return Finish(result);

            string key = def.CoalesceKey != null ? def.CoalesceKey(args) : null;
            string labelCommand, labelSummary;
            HistoryLabels.ForCommand(name, args, out labelCommand, out labelSummary);
            if (result.HistorySummary != null) labelSummary = result.HistorySummary;   // G67: komutun kendi özeti varsa o (args["id"] hilesi yok)
            Commit(before, working, key, name, labelCommand, labelSummary, result.NoChange);
            return Finish(result);
        }

        /// <summary>{"command":"addEffect","args":{...}} ya da bunların DİZİSİ (dizi = Batch).</summary>
        public CommandResult Execute(string json)
        {
            JToken token;
            try
            {
                using (var sr = new System.IO.StringReader(json ?? ""))
                using (var jr = new JsonTextReader(sr) { DateParseHandling = DateParseHandling.None })
                    token = JToken.ReadFrom(jr);
            }
            catch (JsonReaderException ex)
            {
                var bad = new CommandResult();
                bad.Errors.Add(new EngineError(ErrorCodes.InvalidJson,
                    "Komut geçerli JSON değil (satır " + ex.LineNumber + ", konum " + ex.LinePosition + "): " + ex.Message,
                    "örn. {\"command\":\"addMarker\",\"args\":{\"atMs\":1000}} ya da bunların dizisi", "line " + ex.LineNumber + ", position " + ex.LinePosition));
                return Finish(bad);
            }

            var arr = token as JArray;
            if (arr != null) return ExecuteBatch(arr);

            var result = new CommandResult();
            string name;
            JObject args;
            if (!ReadCommandObject(token, "", result.Errors, out name, out args)) return Finish(result);
            return Execute(name, args);
        }

        /// <summary>ATOMİK: biri başarısızsa hiçbiri uygulanmaz (belge ve revision değişmez); başarılıysa TEK geri alma adımı.</summary>
        public CommandResult ExecuteBatch(JArray commands)
        {
            return ExecuteBatchCore(commands, null);
        }

        /// <summary>
        /// G57-B: bir FARE HAREKETİ (sürükleme) boyunca gönderilen Batch'ler TEK geri al adımında birleşir. Aynı hareket kimliğiyle (gestureId)
        /// art arda gelen çağrılar, aralarında kaç ms geçerse geçsin (fareyi bekleten kullanıcı), ilk çağrının "önce" görüntüsünü korur.
        /// Hareket kimliği değişince ya da başka bir komut araya girince yeni adım açılır. Komutlar ExecuteBatch gibi ATOMİKTİR.
        /// </summary>
        public CommandResult ExecuteGesture(string gestureId, JArray commands)
        {
            if (string.IsNullOrEmpty(gestureId)) throw new ArgumentException("gestureId boş olamaz.", "gestureId");
            return ExecuteBatchCore(commands, GesturePrefix + gestureId);
        }

        private CommandResult ExecuteBatchCore(JArray commands, string key)
        {
            var result = new CommandResult();
            if (commands == null || commands.Count == 0)
            {
                result.Errors.Add(new EngineError(ErrorCodes.BatchFailed, "Batch boş: en az bir komut gerekir.",
                    "[{\"command\":\"...\",\"args\":{...}}, ...] biçiminde verin", "batch"));
                return Finish(result);
            }

            string before = _doc.ToJson();
            ProjectDocument working = ProjectDocument.Parse(before).Document;
            // C61: takma ad yalnız Batch'te "as" kullanılmışsa devreye girer (yoksa eski yol, hiçbir değer işlenmez)
            BatchAliases aliases = BatchAliases.AnyAlias(commands) ? new BatchAliases() : null;
            bool allNoChange = true;   // G67: Batch'in her komutu "değiştirmem" dediyse (hepsi dryRun) adım açılmaz
            for (int i = 0; i < commands.Count; i++)
            {
                string prefix = "batch[" + i + "].";
                string name;
                JObject args;
                if (!ReadCommandObject(commands[i], prefix, result.Errors, out name, out args, aliases != null)) return Finish(result);
                CommandDef def = CommandRegistry.Find(name);
                if (def == null)
                {
                    UnknownCommand(result.Errors, name, prefix + "command");
                    return Finish(result);
                }

                string alias = null;
                if (aliases != null)
                {
                    if (!BatchAliases.TryReadName((JObject)commands[i], prefix, result.Errors, out alias)) return Finish(result);
                    if (alias != null && aliases.IsDefined(alias))
                    {
                        result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, "'" + alias + "' takma adı bu Batch'te zaten kullanıldı.",
                            "her komuta farklı bir ad verin (ör. c1, c2)", prefix + "as"));
                        return Finish(result);
                    }
                    args = aliases.Substitute(args, prefix + "args", result.Errors);
                    if (args == null) return Finish(result);
                }

                // Sonraki komutlar öncekilerin sonucuna bağlı olabilir (kimlikler); ilk hatada dur
                int createdBefore = result.CreatedIds.Count;
                int warningsBefore = result.Warnings.Count;
                if (!RunOne(working, def, args, prefix + "args", result)) return Finish(result);
                allNoChange &= result.NoChange;
                var step = new CommandStep { Index = i, Command = name, Alias = alias };
                for (int k = createdBefore; k < result.CreatedIds.Count; k++) step.CreatedIds.Add(result.CreatedIds[k]);
                for (int k = warningsBefore; k < result.Warnings.Count; k++) step.Warnings.Add(result.Warnings[k]);
                result.Steps.Add(step);
                if (alias != null)
                {
                    if (result.CreatedIds.Count == createdBefore)
                    {
                        result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, "'" + name + "' yeni öğe üretmez; 'as' yalnız ekleme komutlarında kullanılır.",
                            "takma adı addClip, addEffect, addText gibi kimlik üreten bir komuta verin", prefix + "as"));
                        return Finish(result);
                    }
                    aliases.Define(alias, result.CreatedIds[createdBefore]);
                }
            }
            string batchCommand, batchSummary;
            HistoryLabels.ForBatch(commands, key != null && key.StartsWith(GesturePrefix, StringComparison.Ordinal), out batchCommand, out batchSummary);
            Commit(before, working, key, "batch", batchCommand, batchSummary, allNoChange);
            return Finish(result);
        }

        public bool Undo()
        {
            if (_undo.Count == 0) return false;
            _redo.Add(_doc.ToJson());
            _redoLabels.Add(_undoLabels[_undoLabels.Count - 1]);
            _undoLabels.RemoveAt(_undoLabels.Count - 1);
            string previous = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            _doc = ProjectDocument.Parse(previous).Document;
            _revision++;
            _lastKey = null;
            RaiseChanged("undo");
            return true;
        }

        public bool Redo()
        {
            if (_redo.Count == 0) return false;
            PushUndo(_doc.ToJson(), _redoLabels[_redoLabels.Count - 1]);
            _redoLabels.RemoveAt(_redoLabels.Count - 1);
            string next = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            _doc = ProjectDocument.Parse(next).Document;
            _revision++;
            _lastKey = null;
            RaiseChanged("redo");
            return true;
        }

        // ---------------------------------------------------------------- G64: geçmiş listesi

        /// <summary>Uygulanmış adım sayısı (= şu anki konum). 0 = hiçbir adım uygulanmamış (başlangıç).</summary>
        public int HistoryPosition { get { return _undoLabels.Count; } }

        /// <summary>
        /// Geçmiş adımları, EN ESKİ → EN YENİ: önce geri alınabilenler (uygulanmış), sonra yinelenebilenler (<see cref="HistoryEntry.IsRedoable"/>).
        /// Şu anki konum: <see cref="HistoryPosition"/> (ilk HistoryPosition adım uygulanmıştır). Her çağrıda yeni kopya döner.
        /// </summary>
        public IReadOnlyList<HistoryEntry> History
        {
            get
            {
                var list = new List<HistoryEntry>(_undoLabels.Count + _redoLabels.Count);
                for (int i = 0; i < _undoLabels.Count; i++)
                {
                    HistoryEntry e = _undoLabels[i].Copy();
                    e.Index = list.Count;
                    list.Add(e);
                }
                // Yığının tepesi = en son geri alınan = sıradaki Yinele; listede uygulanmışların hemen ardından gelir
                for (int i = _redoLabels.Count - 1; i >= 0; i--)
                {
                    HistoryEntry e = _redoLabels[i].Copy();
                    e.Index = list.Count;
                    e.IsRedoable = true;
                    list.Add(e);
                }
                return list;
            }
        }

        /// <summary>
        /// Geçmişte <paramref name="index"/> numaralı adıma kadar (o dahil) uygulanmış duruma atlar: gerekirse o kadar geri alır ya da yineler.
        /// -1 = başlangıç (hiçbir adım uygulanmamış). TEK çağrıdır: belge bir kez ayrıştırılır, Changed olayı bir kez gelir ("jump").
        /// Aralık dışı ya da zaten orada ise false (belge ve olay değişmez).
        /// </summary>
        public bool JumpTo(int index)
        {
            int total = _undoLabels.Count + _redoLabels.Count;
            if (index < -1 || index >= total) return false;
            int target = index + 1;
            if (target == _undoLabels.Count) return false;

            // Ara belgeleri ayrıştırmadan yalnız JSON metinlerini ve etiketleri yığınlar arasında taşırız; sonda TEK Parse
            string cur = _doc.ToJson();
            while (_undoLabels.Count > target)
            {
                _redo.Add(cur);
                _redoLabels.Add(_undoLabels[_undoLabels.Count - 1]);
                _undoLabels.RemoveAt(_undoLabels.Count - 1);
                cur = _undo[_undo.Count - 1];
                _undo.RemoveAt(_undo.Count - 1);
            }
            while (_undoLabels.Count < target)
            {
                _undo.Add(cur);
                _undoLabels.Add(_redoLabels[_redoLabels.Count - 1]);
                _redoLabels.RemoveAt(_redoLabels.Count - 1);
                cur = _redo[_redo.Count - 1];
                _redo.RemoveAt(_redo.Count - 1);
            }
            _doc = ProjectDocument.Parse(cur).Document;
            _revision++;
            _lastKey = null;
            RaiseChanged("jump");
            return true;
        }

        /// <summary>
        /// Komut kutusu yazımı: <c>splitAt {"id":"cl_2","atMs":5000}</c> (komut adı + boşluk + JSON argümanlar; argümansız komutta yalnız ad),
        /// ya da tam JSON ({"command":...} / dizi = Batch). Hepsi sonunda <see cref="Execute(string)"/> yoluna girer; hata mesajları aynıdır.
        /// </summary>
        public CommandResult ExecuteLine(string line)
        {
            string text = (line ?? "").Trim();
            if (text.Length == 0 || text[0] == '{' || text[0] == '[') return Execute(text);

            int space = 0;
            while (space < text.Length && !char.IsWhiteSpace(text[space])) space++;
            string name = text.Substring(0, space);
            string rest = text.Substring(space).Trim();
            var o = new JObject { ["command"] = name };
            if (rest.Length > 0)
            {
                JToken argsToken;
                try
                {
                    using (var sr = new System.IO.StringReader(rest))
                    using (var jr = new JsonTextReader(sr) { DateParseHandling = DateParseHandling.None })
                        argsToken = JToken.ReadFrom(jr);
                }
                catch (JsonReaderException ex)
                {
                    var bad = new CommandResult();
                    bad.Errors.Add(new EngineError(ErrorCodes.InvalidJson,
                        "Argümanlar geçerli JSON değil (konum " + ex.LinePosition + "): " + ex.Message,
                        "yazım: " + name + " {\"id\":\"cl_2\",\"atMs\":5000}", "args"));
                    return Finish(bad);
                }
                o["args"] = argsToken;
            }
            return Execute(o.ToString(Formatting.None));
        }

        /// <summary>
        /// Belgeyi BÜTÜNÜYLE değiştirir (ör. proje dosyası dışarıda — vfxcli, MCP, LLM — değişti). TEK geri alma adımıdır:
        /// Geri Al önceki belgeye döner, Yinele yeniden yükler. Verilen nesnenin derin kopyası alınır (çağıran onu sonra değiştirse de etkilemez).
        /// </summary>
        public void ReplaceDocument(ProjectDocument doc, string reason)
        {
            if (doc == null) throw new ArgumentNullException("doc");
            ProjectDocument copy = doc.Clone();
            PushUndo(_doc.ToJson(), NewEntry(HistoryLabels.ExternalChange, HistoryLabels.ExternalSummary));
            _redo.Clear();
            _redoLabels.Clear();
            _doc = copy;
            _revision++;
            _lastKey = null;
            RaiseChanged(string.IsNullOrEmpty(reason) ? "replace" : reason);
        }

        /// <summary>
        /// Başka bir projeye geçer (Yeni / Aç): belge değişir ve geri al/yinele geçmişi SİLİNİR (önceki projeye Ctrl+Z ile dönülmez).
        /// </summary>
        public void ResetDocument(ProjectDocument doc, string reason)
        {
            if (doc == null) throw new ArgumentNullException("doc");
            _doc = doc.Clone();
            _undo.Clear();
            _redo.Clear();
            _undoLabels.Clear();
            _redoLabels.Clear();
            _revision++;
            _lastKey = null;
            RaiseChanged(string.IsNullOrEmpty(reason) ? "reset" : reason);
        }

        // ---------------------------------------------------------------- İç

        /// <summary>Tek komutu çalışma kopyasına uygular: önce şemadan doğrular, sonra anlamsal kurallar. Başarılıysa true.</summary>
        private bool RunOne(ProjectDocument working, CommandDef def, JObject args, string argsPath, CommandResult result)
        {
            int before = result.Errors.Count;
            ArgsValidator.Validate(args, def.Info.ArgsSchema, argsPath, result.Errors);
            if (result.Errors.Count > before) return false;

            var ctx = new CommandContext
            {
                Doc = working,
                Effects = _effects,
                Rng = _rng,
                Errors = result.Errors,
                Warnings = result.Warnings,
                Created = result.CreatedIds
            };
            TrackLock.Check(working, def.Info.Name, args, result.Errors, argsPath);   // G43-c: kilitli izdeki öğe değiştirilemez
            if (result.Errors.Count > before) return false;
            def.Apply(ctx, args, argsPath);
            if (result.Errors.Count > before) return false;
            if (ctx.HistorySummary != null) result.HistorySummary = ctx.HistorySummary;   // G67: niyet komutunun açık özeti
            result.NoChange = ctx.NoChange;
            working.ResolveUntilEnd();   // C63: proje uzadı/kısaldıysa "untilEnd" efektlerin tutması hemen uyar (untilEnd yoksa hiçbir şey yapmaz)

            // Güvenlik ağı: komut belgeyi okunamaz bırakmasın (ör. üst üste binme, kural dışı anahtar). Bırakırsa komut hata sayılır, belge değişmez.
            ProjectLoadResult check = ProjectDocument.Parse(working.ToJson());
            foreach (EngineError e in check.Errors)
                result.Errors.Add(new EngineError(e.Code, "'" + def.Info.Name + "' belgeyi geçersiz bırakırdı: " + e.Message, e.Hint, argsPath + " → " + e.Path));
            return result.Errors.Count == before;
        }

        private void Commit(string before, ProjectDocument working, string key, string reason, string labelCommand, string labelSummary, bool noChange = false)
        {
            // G67: komut "belgeyi değiştirmem" dediyse (dryRun) VE belge gerçekten bayt bayt aynıysa geri al adımı AÇILMAZ, Revision artmaz,
            // Changed olayı atılmaz (arayüz yalnız yeniden çizer/kirli bayrağı koyar; değişmeyene gerek yok). Birleşme penceresi (_lastKey/_lastTime)
            // da dokunulmadan kalır: araya giren boş komut sürüklemeyi bölmez. Bayraksız komutlar eskisi gibi adım açar (G46 testi buna dayanır).
            if (noChange && string.Equals(before, working.ToJson(), StringComparison.Ordinal)) return;
            DateTime now = _clock();
            bool gesture = key != null && key.StartsWith(GesturePrefix, StringComparison.Ordinal);
            bool merge = key != null && key == _lastKey && (gesture || (now - _lastTime).TotalMilliseconds <= CoalesceWindowMs);
            if (!merge)
            {
                PushUndo(before, NewEntry(labelCommand, labelSummary));
            }
            else if (_undoLabels.Count > 0)
            {
                // Birleşen adım: tek satır kalır, en son değeri ve zamanı gösterir
                HistoryEntry top = _undoLabels[_undoLabels.Count - 1];
                top.Summary = labelSummary;
                top.Time = now;
            }
            _redo.Clear();
            _redoLabels.Clear();
            _doc = working;
            _revision++;
            _lastKey = key;
            _lastTime = now;
            RaiseChanged(reason);
        }

        private void PushUndo(string json, HistoryEntry entry)
        {
            _undo.Add(json);
            _undoLabels.Add(entry);
            if (_undo.Count > HistoryLimit)
            {
                _undo.RemoveAt(0);
                _undoLabels.RemoveAt(0);
            }
        }

        private HistoryEntry NewEntry(string command, string summary)
        {
            return new HistoryEntry { Command = command, Summary = summary, Time = _clock() };
        }

        private CommandResult Finish(CommandResult r)
        {
            r.Revision = _revision;
            return r;
        }

        private void RaiseChanged(string reason)
        {
            var handler = Changed;
            if (handler != null) handler(this, new DocumentChangedEventArgs(_revision, reason));
        }

        private static void UnknownCommand(List<EngineError> errors, string name, string path)
        {
            errors.Add(new EngineError(ErrorCodes.UnknownCommand, "Bilinmeyen komut: '" + name + "'.",
                Suggest.Hint(name, CommandRegistry.Names, "geçerli komutlar"), path));
        }

        /// <summary>{"command":"x","args":{...}} biçimini çözer.</summary>
        private static bool ReadCommandObject(JToken token, string prefix, List<EngineError> errors, out string name, out JObject args, bool allowAs = false)
        {
            name = null;
            args = null;
            var o = token as JObject;
            if (o == null)
            {
                errors.Add(new EngineError(ErrorCodes.BadType, "Komut nesne olmalı: {\"command\":\"...\",\"args\":{...}}.", null, prefix.TrimEnd('.').Length == 0 ? "$" : prefix.TrimEnd('.')));
                return false;
            }
            int before = errors.Count;
            foreach (JProperty p in o.Properties().Where(p => p.Name != "command" && p.Name != "args" && !(allowAs && p.Name == "as")))
                errors.Add(new EngineError(ErrorCodes.UnknownArg, "Komut nesnesinde bilinmeyen alan: '" + p.Name + "'.",
                    Suggest.Hint(p.Name, new[] { "command", "args" }, "geçerli alanlar"), prefix + p.Name));
            JToken cmd = o["command"];
            if (cmd == null)
                errors.Add(new EngineError(ErrorCodes.MissingArg, "'command' alanı eksik.", "komut adını verin, ör. \"addEffect\"", prefix + "command"));
            else if (cmd.Type != JTokenType.String)
                errors.Add(new EngineError(ErrorCodes.BadType, "'command' metin olmalı.", null, prefix + "command"));
            JToken a = o["args"];
            if (a == null) args = new JObject();
            else if (a.Type != JTokenType.Object)
                errors.Add(new EngineError(ErrorCodes.BadType, "'args' nesne olmalı.", null, prefix + "args"));
            else args = (JObject)a;
            if (errors.Count > before) return false;
            name = (string)cmd;
            return true;
        }
    }
}
