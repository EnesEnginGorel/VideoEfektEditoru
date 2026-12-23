using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Shell;
using MyProject.UI.Presets;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G107: "Kelime" sekmesinde tek kelimenin yazısı, başlangıcı ve süresi (setWord). Kelimeye tıklamak oynatma kafasını o kelimeye götürür.
    public partial class TextInspector
    {
        private readonly ChipBar _wordChips = new ChipBar { MaxRows = 5, AccessibleName = UiText.T("textInsp.wordList") };
        private readonly RoundInputBox _wordText = new RoundInputBox { AccessibleName = UiText.T("textInsp.wordText"), MaxLength = 200 };
        private readonly ScrubSlider _wordStart = new ScrubSlider(), _wordLength = new ScrubSlider();
        private readonly System.Windows.Forms.Timer _wordTimer = new System.Windows.Forms.Timer { Interval = TextDebounceMs };
        private Control[] _wordRows;
        private int _word;
        private string _wordItem, _wordGesture;
        private bool _wordDirty;
        private bool? _joined;   // sürüklenen kenar komşu kelimeye bitişik mi (hareket boyunca değişmez)

        private Control[] BuildWordRows()
        {
            Slider(_wordStart, UiText.T("textInsp.wordStart"), UiText.T("textInsp.wordStartTip"), 0, 1000, 10, 0, "ms", 0);
            Slider(_wordLength, UiText.T("textInsp.wordLength"), UiText.T("textInsp.wordLengthTip"), 1, 1000, 10, 0, "ms", 300);
            _wordStart.IsInteger = _wordLength.IsInteger = true;
            var chips = new Panel { Dock = DockStyle.Top };
            _wordChips.Dock = DockStyle.Top;
            chips.Controls.Add(_wordChips);
            _wordChips.SizeChanged += (s, e) =>
            {
                int h = _wordChips.Height + UiTheme.Space2;
                if (_off.Contains(chips)) { _fullHeights[chips] = h; return; }
                if (chips.Height == h) return;
                chips.Height = h;
                LayoutCards();
            };

            _wordChips.SelectionChanged += (s, e) =>
            {
                if (_loading || _wordChips.Selected == null) return;
                FlushWord();
                _word = int.Parse(_wordChips.Selected, CultureInfo.InvariantCulture);
                LoadWords();
                TextItem item = Current;
                if (item != null && _word < item.Words.Count) SeekTo(item.StartMs + item.Words[_word].StartMs);
            };
            _wordText.InnerTextBox.TextChanged += (s, e) => { if (_loading || _itemId == null) return; _wordDirty = true; _wordTimer.Stop(); _wordTimer.Start(); };
            _wordText.InnerTextBox.GotFocus += (s, e) => _wordGesture = NewGesture();   // kutudan çıkana kadar yazılan her şey tek geri al adımı
            _wordText.InnerTextBox.Leave += (s, e) => { FlushWord(); LoadWords(); };
            _wordText.InnerTextBox.KeyDown += (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; FlushWord(); LoadWords(); };
            _wordTimer.Tick += (s, e) => FlushWord();
            foreach (ScrubSlider slider in new[] { _wordStart, _wordLength })
            {
                ScrubSlider x = slider;
                x.InteractionStarted += (s, e) => { _gesture = NewGesture(); _joined = null; };
                x.ValueCommitted += (s, e) => { _gesture = null; _joined = null; LoadWords(); };
                x.ValueChanged += (s, e) => { if (!_loading) SendWordTime(x == _wordStart); };
            }
            return _wordRows = new Control[]
            {
                chips, new ParamRow(UiText.T("textInsp.wordText"), UiText.T("textInsp.wordTextTip"), _wordText, 0, null),
                new ParamPanel.ScrubLine(_wordStart, null), new ParamPanel.ScrubLine(_wordLength, null)
            };
        }

        private List<TextWord> Words { get { TextItem t = Current; return t == null || t.Words == null ? new List<TextWord>() : t.Words; } }

        /// <summary>Kelime düğmelerini ve seçili kelimenin değerlerini belgeden yükler; kelime zamanı yoksa satırlar gizlidir.</summary>
        private void LoadWords()
        {
            List<TextWord> words = Words;
            TextItem item = Current;
            bool was = _loading;
            _loading = true;
            try
            {
                _split.Text = words.Count > 0 ? UiText.T("textInsp.splitAgain") : UiText.T("textInsp.split");
                _tips.SetToolTip(_split, words.Count > 0 ? UiText.T("textInsp.splitAgainTip") : UiText.T("textInsp.splitTip"));
                foreach (Control c in _wordRows) if (_off.Contains(c) != (words.Count == 0)) SetRowShown(c, words.Count > 0);
                if (words.Count == 0) { _wordItem = null; return; }
                if (_wordItem != _itemId)
                {
                    // Yeni yazı (ya da yeni bölünmüş): oynatma kafasının üstünde durduğu kelime
                    _wordItem = _itemId;
                    _wordDirty = false;
                    long at = PlayheadMs - item.StartMs;
                    _word = Math.Max(0, words.FindLastIndex(w => w.StartMs <= at));
                }
                _word = Math.Min(_word, words.Count - 1);
                _wordChips.SetChips(words.Select((w, i) => new KeyValuePair<string, string>(i.ToString(CultureInfo.InvariantCulture), w.Text)), _word.ToString(CultureInfo.InvariantCulture));
                TextWord word = words[_word];
                if (!_wordDirty && _wordText.Text != word.Text) _wordText.Text = word.Text;
                if (!_wordStart.IsDragging && !_wordStart.IsEditing && !_wordLength.IsDragging && !_wordLength.IsEditing)
                {
                    long end = word.StartMs + word.DurationMs, min = WordTiming.MinMs(word);
                    Range(_wordStart, WordTiming.EarliestStart(words, _word), end - min, word.StartMs);
                    Range(_wordLength, min, WordTiming.LatestEnd(words, _word, item.DurationMs) - word.StartMs, word.DurationMs);
                }
            }
            finally { _loading = was; }
            LayoutCards();
        }

        private static void Range(ScrubSlider s, long min, long max, long value)
        {
            if (value > s.Maximum) { s.Maximum = max; s.Minimum = min; } else { s.Minimum = min; s.Maximum = max; }
            s.DefaultValue = value;   // çift tık değeri değiştirmesin: kelimenin "varsayılan" zamanı yoktur
            s.Value = value;
        }

        private void SendWordTime(bool start)
        {
            List<TextWord> words = Words;
            if (_session == null || _word >= words.Count) return;
            if (!_joined.HasValue) _joined = start ? WordTiming.TouchesPrevious(words, _word) : WordTiming.TouchesNext(words, _word);
            RunGesture(start ? WordTiming.MoveStart(_itemId, words, _word, (long)_wordStart.Value, _joined.Value) : WordTiming.MoveEnd(_itemId, words, _word, words[_word].StartMs + (long)_wordLength.Value, _joined.Value));
        }

        /// <summary>Bekleyen kelime yazısını gönderir. Boş kelime gönderilmez (eski yazı geri gelir).</summary>
        private void FlushWord()
        {
            _wordTimer.Stop();
            if (!_wordDirty) return;
            _wordDirty = false;
            TextItem item = Current;
            string value = _wordText.Text.Trim();
            if (item == null || _word >= Words.Count || value.Length == 0 || item.Words[_word].Text == value) return;
            string keep = _gesture;
            _gesture = _wordGesture;
            try { RunGesture(new JArray { WordTiming.Word(_itemId, _word, null, null, value) }); }
            finally { _gesture = keep; }
            _header.SetContent(Current.Text, InspectorHeader.Range(UiText.T("shell.text"), item.StartMs, item.StartMs + item.DurationMs), System.Drawing.Color.Empty);
            bool was = _loading;
            _loading = true;
            try { _text.Text = (Current.Text ?? "").Replace("\n", "\r\n"); }
            finally { _loading = was; }
            _wordChips.SetChips(Words.Select((w, i) => new KeyValuePair<string, string>(i.ToString(CultureInfo.InvariantCulture), w.Text)), _word.ToString(CultureInfo.InvariantCulture));
        }

        // ---------------------------------------------------------------- Test erişimcileri

        public ChipBar WordChips { get { return _wordChips; } }
        public RoundInputBox WordTextBox { get { return _wordText; } }
        public ScrubSlider WordStartBox { get { return _wordStart; } }
        public ScrubSlider WordLengthBox { get { return _wordLength; } }
        public bool WordRowsShown { get { return !_off.Contains(_wordRows[0]); } }
    }

    /// <summary>
    /// Kelime sınırlarını oynatan setWord dizileri. Bitişik kelimelerin ortak sınırı birlikte oynar (karaokede boşluk ya da örtüşme kalmasın); arada boşluk
    /// varsa yalnız bu kelime değişir. Motor her komuttan sonra örtüşmeye baktığı için önce daralan kelime yazılır.
    /// </summary>
    internal static class WordTiming
    {
        private const long Shortest = 20;   // sürükleyerek inilebilen en kısa kelime

        public static long MinMs(TextWord w) { return Math.Min(Shortest, w.DurationMs); }
        private static long EndOf(TextWord w) { return w.StartMs + w.DurationMs; }

        public static bool TouchesPrevious(IList<TextWord> w, int i) { return i > 0 && EndOf(w[i - 1]) == w[i].StartMs; }
        public static bool TouchesNext(IList<TextWord> w, int i) { return i < w.Count - 1 && EndOf(w[i]) == w[i + 1].StartMs; }

        public static long EarliestStart(IList<TextWord> w, int i)
        {
            if (i == 0) return 0;
            return TouchesPrevious(w, i) ? w[i - 1].StartMs + MinMs(w[i - 1]) : EndOf(w[i - 1]);
        }

        public static long LatestEnd(IList<TextWord> w, int i, long itemMs)
        {
            if (i == w.Count - 1) return itemMs;
            return TouchesNext(w, i) ? EndOf(w[i + 1]) - MinMs(w[i + 1]) : w[i + 1].StartMs;
        }

        public static JArray MoveStart(string id, IList<TextWord> w, int i, long start, bool joined)
        {
            var list = new List<JObject> { Word(id, i, start, EndOf(w[i]) - start) };
            if (joined) list.Insert(start < w[i].StartMs ? 0 : 1, Word(id, i - 1, null, start - w[i - 1].StartMs));
            return new JArray(list);
        }

        public static JArray MoveEnd(string id, IList<TextWord> w, int i, long end, bool joined)
        {
            var list = new List<JObject> { Word(id, i, null, end - w[i].StartMs) };
            if (joined) list.Insert(end > EndOf(w[i]) ? 0 : 1, Word(id, i + 1, end, EndOf(w[i + 1]) - end));
            return new JArray(list);
        }

        public static JObject Word(string id, int index, long? start, long? length, string text = null)
        {
            var a = new JObject { ["id"] = id, ["index"] = index };
            if (start.HasValue) a["startMs"] = start.Value;
            if (length.HasValue) a["durationMs"] = length.Value;
            if (text != null) a["text"] = text;
            return new JObject { ["command"] = "setWord", ["args"] = a };
        }
    }
}
