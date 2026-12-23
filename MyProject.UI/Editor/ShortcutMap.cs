using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>Kısayolu olan bir editör eylemi: kimlik (kodda ve json'da), ekranda görünen ad, varsayılan tuşlar.</summary>
    public sealed class ShortcutAction
    {
        public string Id;
        /// <summary>Adı her okuyuşta üretir: dil sonradan değişse de doğru dil görünür.</summary>
        public Func<string> LabelSource;
        public string Label { get { return LabelSource(); } }
        public Keys[] Defaults;
        /// <summary>true: eylemi zaman çizgisi yapar (seçim, kırpma, yakınlaştırma…); false: form yapar (oynat, geri al, medya ekle…).</summary>
        public bool TimelineScoped;
    }

    /// <summary>
    /// Kısayol tablosu — TEK YERDE: eylem kimliği → tuş(lar). Varsayılanlar kodda; kullanıcının değiştirdikleri
    /// %APPDATA%\VideoEfektEditoru\shortcuts.json dosyasında (veritabanı değil, kişisel ayar; yalnız varsayılandan FARKLI olanlar yazılır).
    /// Tuş = Keys değeri (modifier bayraklarıyla): "S" ile "Shift+S" ayrı tuşlardır.
    /// </summary>
    public sealed class ShortcutMap
    {
        public const int SchemaVersion = 1;

        // Eylem kimlikleri (kodda yazım hatası olmasın diye sabit)
        public const string PlayPause = "playPause", StepBack = "stepBack", StepForward = "stepForward",
            StepSecondBack = "stepSecondBack", StepSecondForward = "stepSecondForward", GoStart = "goStart", GoEnd = "goEnd",
            Split = "split", Delete = "delete", RippleDelete = "rippleDelete", TrimStart = "trimStart", TrimEnd = "trimEnd",
            Duplicate = "duplicate", Undo = "undo", Redo = "redo", SelectAll = "selectAll", Deselect = "deselect",
            AddMarker = "addMarker", Group = "group", Ungroup = "ungroup", AddMedia = "addMedia",
            ZoomIn = "zoomIn", ZoomOut = "zoomOut", Fit = "fit",
            SplitAll = "splitAll", ToggleKeyframe = "toggleKeyframe", PrevKeyframe = "prevKeyframe", NextKeyframe = "nextKeyframe",
            Cut = "cut", Copy = "copy", Paste = "paste", CloseGap = "closeGap",
            CropMode = "cropMode", SaveCombo = "saveCombo",
            LayerUp = "layerUp", LayerDown = "layerDown";

        private static ShortcutAction A(string id, Func<string> label, bool timeline, params Keys[] defaults)
        {
            return new ShortcutAction { Id = id, LabelSource = label, Defaults = defaults, TimelineScoped = timeline };
        }

        /// <summary>Bütün eylemler, ekranda görünme sırasıyla.</summary>
        public static readonly IReadOnlyList<ShortcutAction> Actions = new List<ShortcutAction>
        {
            A(PlayPause, () => UiText.T("shortcuts.playPause"), false, Keys.Space),
            A(StepBack, () => UiText.T("shortcuts.stepBack"), false, Keys.Left),
            A(StepForward, () => UiText.T("shortcuts.stepForward"), false, Keys.Right),
            A(StepSecondBack, () => UiText.T("shortcuts.stepSecondBack"), false, Keys.Shift | Keys.Left),
            A(StepSecondForward, () => UiText.T("shortcuts.stepSecondForward"), false, Keys.Shift | Keys.Right),
            A(GoStart, () => UiText.T("shortcuts.goStart"), false, Keys.Home),
            A(GoEnd, () => UiText.T("shortcuts.goEnd"), false, Keys.End),
            A(Split, () => UiText.T("shortcuts.split"), true, Keys.S, Keys.Control | Keys.B),
            A(Delete, () => UiText.T("shortcuts.delete"), true, Keys.Delete),
            A(RippleDelete, () => UiText.T("shortcuts.rippleDelete"), true, Keys.Shift | Keys.Delete),
            A(SplitAll, () => UiText.T("shortcuts.splitAll"), true, Keys.Shift | Keys.S),
            A(TrimStart, () => UiText.T("shortcuts.trimStart"), true, Keys.Q),
            A(TrimEnd, () => UiText.T("shortcuts.trimEnd"), true, Keys.W),
            A(CloseGap, () => UiText.T("shortcuts.closeGap"), true),
            A(ToggleKeyframe, () => UiText.T("shortcuts.toggleKeyframe"), true, Keys.K),
            A(PrevKeyframe, () => UiText.T("shortcuts.prevKeyframe"), true, Keys.Alt | Keys.Left),
            A(NextKeyframe, () => UiText.T("shortcuts.nextKeyframe"), true, Keys.Alt | Keys.Right),
            A(Cut, () => UiText.T("shortcuts.cut"), true, Keys.Control | Keys.X),
            A(Copy, () => UiText.T("shortcuts.copy"), true, Keys.Control | Keys.C),
            A(Paste, () => UiText.T("shortcuts.paste"), true, Keys.Control | Keys.V),
            A(Duplicate, () => UiText.T("shortcuts.duplicate"), true, Keys.Control | Keys.D),
            A(Undo, () => UiText.T("shortcuts.undo"), false, Keys.Control | Keys.Z),
            A(Redo, () => UiText.T("shortcuts.redo"), false, Keys.Control | Keys.Y),
            A(SelectAll, () => UiText.T("shortcuts.selectAll"), true, Keys.Control | Keys.A),
            A(Deselect, () => UiText.T("shortcuts.deselect"), true, Keys.Escape),
            A(AddMarker, () => UiText.T("shortcuts.addMarker"), true, Keys.M),
            A(Group, () => UiText.T("shortcuts.group"), true, Keys.Control | Keys.G),
            A(Ungroup, () => UiText.T("shortcuts.ungroup"), true, Keys.Control | Keys.Shift | Keys.G),
            A(SaveCombo, () => UiText.T("combo.shortcut"), true, Keys.Control | Keys.Shift | Keys.K),
            A(LayerUp, () => UiText.T("timeline.layerUp"), true, Keys.Control | Keys.Up),
            A(LayerDown, () => UiText.T("timeline.layerDown"), true, Keys.Control | Keys.Down),
            A(AddMedia, () => UiText.T("shortcuts.addMedia"), false, Keys.Control | Keys.I),
            A(CropMode, () => UiText.T("shortcuts.cropMode"), false, Keys.C),
            A(ZoomIn, () => UiText.T("shortcuts.zoomIn"), true, Keys.Oemplus, Keys.Add),
            A(ZoomOut, () => UiText.T("shortcuts.zoomOut"), true, Keys.OemMinus, Keys.Subtract),
            A(Fit, () => UiText.T("shortcuts.fit"), true, Keys.Shift | Keys.Z)
        };

        /// <summary>Atanamayan tuşlar (uygulamanın sabit kısayolları ve sistem tuşları).</summary>
        private static readonly Keys[] Reserved =
        {
            Keys.Control | Keys.S, Keys.Control | Keys.Shift | Keys.S, Keys.Control | Keys.O, Keys.Control | Keys.E, Keys.Control | Keys.K,
            Keys.Alt | Keys.F4, Keys.Tab, Keys.Shift | Keys.Tab, Keys.Enter
        };

        /// <summary>Test kancası: null değilse dosya yolu budur (gerçek %APPDATA% dosyasına dokunulmasın).</summary>
        public static string SettingsPathOverride;

        public static string SettingsPath
        {
            get
            {
                if (SettingsPathOverride != null) return SettingsPathOverride;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VideoEfektEditoru", "shortcuts.json");
            }
        }

        private readonly Dictionary<string, List<Keys>> _bindings = new Dictionary<string, List<Keys>>(StringComparer.Ordinal);
        private Dictionary<Keys, string> _lookup;

        /// <summary>Fare tekerleği: "time" = zamanda kaydır (varsayılan; Shift+tekerlek izlerde) ya da "tracks" = izlerde kaydır (Shift+tekerlek zamanda).</summary>
        public string WheelMode
        {
            get { return _wheelMode; }
            set { string v = value == "tracks" ? "tracks" : "time"; if (v == _wheelMode) return; _wheelMode = v; Touch(); }
        }
        private string _wheelMode = "time";

        /// <summary>Atama değişince tetiklenir (diyalog, ipuçları yenilenir).</summary>
        public event EventHandler Changed;

        /// <summary>Dosya okunurken sorun çıktıysa anlaşılır açıklama (varsayılanlara dönülmüştür); yoksa null.</summary>
        public string LoadWarning { get; private set; }

        /// <summary>Varsayılan tablo (hiçbir dosyaya bakmaz).</summary>
        public ShortcutMap()
        {
            ResetAll(false);
        }

        public static ShortcutAction Find(string id)
        {
            return Actions.FirstOrDefault(a => a.Id == id);
        }

        // ---------------------------------------------------------------- Sorgu

        /// <summary>Eylemin şu anki tuşları.</summary>
        public IList<Keys> KeysOf(string actionId)
        {
            List<Keys> list;
            return _bindings.TryGetValue(actionId, out list) ? list.ToList() : new List<Keys>();
        }

        /// <summary>Tuş hangi eyleme bağlı (yoksa null). keyData: ProcessCmdKey/KeyEventArgs.KeyData.</summary>
        public string Resolve(Keys keyData)
        {
            if (_lookup == null)
            {
                _lookup = new Dictionary<Keys, string>();
                foreach (ShortcutAction a in Actions)
                    foreach (Keys k in _bindings[a.Id])
                        if (!_lookup.ContainsKey(k)) _lookup[k] = a.Id;
            }
            string id;
            return _lookup.TryGetValue(keyData, out id) ? id : null;
        }

        /// <summary>Ekranda gösterilecek tuş listesi: "S, Ctrl+B" (atanmamışsa "—").</summary>
        public string Describe(string actionId)
        {
            IList<Keys> keys = KeysOf(actionId);
            return keys.Count == 0 ? "—" : string.Join(", ", keys.Select(Format));
        }

        /// <summary>İpucu için: "Böl (S, Ctrl+B)".</summary>
        public string TipFor(string actionId, string text)
        {
            IList<Keys> keys = KeysOf(actionId);
            return keys.Count == 0 ? text : text + " (" + string.Join(", ", keys.Select(Format)) + ")";
        }

        /// <summary>Bu tuş başka bir eylemde mi? (exceptActionId hariç); yoksa null.</summary>
        public ShortcutAction ConflictFor(Keys key, string exceptActionId)
        {
            string id = Resolve(key);
            return id == null || id == exceptActionId ? null : Find(id);
        }

        /// <summary>Varsayılandan farklı mı?</summary>
        public bool IsCustom(string actionId)
        {
            ShortcutAction a = Find(actionId);
            return a != null && !_bindings[actionId].SequenceEqual(a.Defaults);
        }

        // ---------------------------------------------------------------- Değiştirme

        /// <summary>
        /// Tuş atanabilir mi? Uygulamanın sabit kısayolları (Ctrl+S, Ctrl+O, Ctrl+E…), yalnız değiştirici tuşlar ve Tab/Enter reddedilir.
        /// Reddedilirse anlaşılır Türkçe açıklama döner, uygunsa null.
        /// </summary>
        public static string CheckAssignable(Keys key)
        {
            Keys code = key & Keys.KeyCode;
            if (code == Keys.None || code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu)
                return UiText.T("shortcuts.modifierOnly");
            if (Reserved.Contains(key))
                return UiText.F("shortcuts.reserved", Format(key));
            return null;
        }

        /// <summary>
        /// Eylemin tuşunu değiştirir (eski tuşların hepsi gider, yenisi tek tuş olur). Tuş başka bir eylemdeyse ve steal=false ise
        /// DEĞİŞTİRMEZ, çakışan eylemi döner; steal=true ise tuşu o eylemden alır.
        /// </summary>
        public bool Assign(string actionId, Keys key, bool steal, out ShortcutAction conflict)
        {
            conflict = null;
            if (Find(actionId) == null) throw new ArgumentException(UiText.F("shortcuts.unknownAction", actionId, string.Join(", ", Actions.Select(a => a.Id))));
            if (CheckAssignable(key) != null) return false;
            conflict = ConflictFor(key, actionId);
            if (conflict != null)
            {
                if (!steal) return false;
                _bindings[conflict.Id].Remove(key);
            }
            _bindings[actionId] = new List<Keys> { key };
            Touch();
            return true;
        }

        /// <summary>Eylemi varsayılan tuşlarına döndürür. Varsayılan tuş başka eylemde kaldıysa o eylemden alınmaz: eylem yalnız boş tuşları geri alır.</summary>
        public void Reset(string actionId)
        {
            ShortcutAction a = Find(actionId);
            if (a == null) return;
            _bindings[actionId] = a.Defaults.Where(k => ConflictFor(k, actionId) == null).ToList();
            Touch();
        }

        public void ResetAll() { ResetAll(true); }

        private void ResetAll(bool notify)
        {
            _bindings.Clear();
            _wheelMode = "time";
            foreach (ShortcutAction a in Actions) _bindings[a.Id] = a.Defaults.ToList();
            _lookup = null;
            if (notify) Touch();
        }

        private void Touch()
        {
            _lookup = null;
            var h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }

        // ---------------------------------------------------------------- Dosya

        /// <summary>Kullanıcı dosyasından yükler; dosya yoksa varsayılanlar. Bozuk dosya uygulamayı DÜŞÜRMEZ: varsayılanlar + LoadWarning.</summary>
        public static ShortcutMap Load()
        {
            return Load(SettingsPath);
        }

        public static ShortcutMap Load(string path)
        {
            var map = new ShortcutMap();
            if (!File.Exists(path)) return map;
            try
            {
                JObject root = JObject.Parse(File.ReadAllText(path, new UTF8Encoding(false)));
                int ver = root["schemaVersion"] != null ? (int)root["schemaVersion"] : 0;
                if (ver != SchemaVersion)
                {
                    map.LoadWarning = UiText.F("shortcuts.schemaVersion", ver, SchemaVersion);
                    return map;
                }
                if ((string)root["wheelMode"] == "tracks") map._wheelMode = "tracks";
                var shortcuts = root["shortcuts"] as JObject;
                if (shortcuts == null) return map;
                var warnings = new List<string>();
                foreach (JProperty p in shortcuts.Properties())
                {
                    if (Find(p.Name) == null) { warnings.Add(UiText.F("shortcuts.skippedAction", p.Name)); continue; }
                    var keys = new List<Keys>();
                    foreach (JToken t in (p.Value as JArray) ?? new JArray())
                    {
                        Keys k;
                        if (TryParse((string)t, out k) && CheckAssignable(k) == null && !keys.Contains(k)) keys.Add(k);
                        else warnings.Add(UiText.F("shortcuts.skippedKey", p.Name, (string)t));
                    }
                    map._bindings[p.Name] = keys;
                }
                // aynı tuş iki eylemde kalmışsa (elle düzenlenmiş dosya): ilk eylem (Actions sırası) kalır
                var seen = new HashSet<Keys>();
                foreach (ShortcutAction a in Actions)
                    map._bindings[a.Id] = map._bindings[a.Id].Where(k => seen.Add(k)).ToList();
                if (warnings.Count > 0) map.LoadWarning = "shortcuts.json: " + string.Join("; ", warnings) + ".";
                map._lookup = null;
            }
            catch (Exception ex)
            {
                var clean = new ShortcutMap();
                clean.LoadWarning = UiText.F("shortcuts.readFailed", ex.Message);
                return clean;
            }
            return map;
        }

        /// <summary>
        /// Dosyaya yazar: yalnız varsayılandan farklı eylemler (hiç fark yoksa dosya silinir). Boş liste = tuşsuz bırakıldı.
        /// Yazılamazsa false + hata metni.
        /// </summary>
        public bool Save(out string error)
        {
            return Save(SettingsPath, out error);
        }

        public bool Save(string path, out string error)
        {
            error = null;
            try
            {
                var shortcuts = new JObject();
                foreach (ShortcutAction a in Actions)
                    if (IsCustom(a.Id))
                        shortcuts[a.Id] = new JArray(_bindings[a.Id].Select(k => (object)Canonical(k)).ToArray());
                if (shortcuts.Count == 0 && _wheelMode == "time")
                {
                    if (File.Exists(path)) File.Delete(path);
                    return true;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var root = new JObject { ["schemaVersion"] = SchemaVersion, ["shortcuts"] = shortcuts };
                if (_wheelMode != "time") root["wheelMode"] = _wheelMode;   // yalnız varsayılandan farklıysa
                string part = path + ".part";
                File.WriteAllText(part, root.ToString(Newtonsoft.Json.Formatting.Indented), new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(part, path);
                return true;
            }
            catch (Exception ex)
            {
                error = UiText.F("shortcuts.saveFailed", path, ex.Message);
                return false;
            }
        }

        // ---------------------------------------------------------------- Metin biçimleri

        /// <summary>json biçimi (dile bağlı değil): "Ctrl+Shift+G", "Delete", "Oemplus".</summary>
        public static string Canonical(Keys key)
        {
            var sb = new StringBuilder();
            if ((key & Keys.Control) != 0) sb.Append("Ctrl+");
            if ((key & Keys.Shift) != 0) sb.Append("Shift+");
            if ((key & Keys.Alt) != 0) sb.Append("Alt+");
            sb.Append((key & Keys.KeyCode).ToString());
            return sb.ToString();
        }

        public static bool TryParse(string text, out Keys key)
        {
            key = Keys.None;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string[] parts = text.Split('+');
            Keys result = Keys.None;
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (i < parts.Length - 1)
                {
                    switch (p.ToLowerInvariant())
                    {
                        case "ctrl": result |= Keys.Control; break;
                        case "shift": result |= Keys.Shift; break;
                        case "alt": result |= Keys.Alt; break;
                        default: return false;
                    }
                }
                else
                {
                    Keys code;
                    if (p.Length == 0 || !Enum.TryParse(p, true, out code) || (code & Keys.Modifiers) != 0 || code == Keys.None) return false;
                    result |= code;
                }
            }
            key = result;
            return true;
        }

        /// <summary>Ekranda görünen biçim: "Ctrl+Shift+G", "Boşluk", "Del", "←".</summary>
        public static string Format(Keys key)
        {
            var sb = new StringBuilder();
            if ((key & Keys.Control) != 0) sb.Append("Ctrl+");
            if ((key & Keys.Shift) != 0) sb.Append("Shift+");
            if ((key & Keys.Alt) != 0) sb.Append("Alt+");
            sb.Append(KeyName(key & Keys.KeyCode));
            return sb.ToString();
        }

        private static string KeyName(Keys code)
        {
            switch (code)
            {
                case Keys.Space: return UiText.T("shortcuts.keySpace");
                case Keys.Delete: return "Del";
                case Keys.Escape: return "Esc";
                case Keys.Left: return "←";
                case Keys.Right: return "→";
                case Keys.Up: return "↑";
                case Keys.Down: return "↓";
                case Keys.Oemplus: return "+";
                case Keys.Add: return "Num +";
                case Keys.OemMinus: return "−";
                case Keys.Subtract: return "Num −";
                case Keys.Back: return UiText.T("shortcuts.keyBackspace");
                case Keys.Return: return UiText.T("shortcuts.keyEnter");
                case Keys.PageUp: return UiText.T("shortcuts.keyPageUp");
                case Keys.PageDown: return UiText.T("shortcuts.keyPageDown");
            }
            if (code >= Keys.D0 && code <= Keys.D9) return ((int)code - (int)Keys.D0).ToString(CultureInfo.InvariantCulture);
            return code.ToString();
        }
    }
}
