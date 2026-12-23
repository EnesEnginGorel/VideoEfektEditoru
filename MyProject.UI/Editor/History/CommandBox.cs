using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Komut kutusu (G64): tek satır metin + [Çalıştır]. Yazım: <c>splitAt {"id":"cl_2","atMs":5000}</c> ya da tam JSON ({"command":…} / dizi = Batch).
    /// Enter = çalıştır, Yukarı/Aşağı = son 20 komut, Tab = komut adı tamamla. İş mantığı yok: kutu yalnız
    /// <see cref="EditorSession.ExecuteLine"/> çağırır (hata mesajları EditorSession'ın kendi Türkçe mesajlarıdır); sonuç altta tek özet satırı.
    /// Çalıştırılan komut normal bir geçmiş adımıdır (Ctrl+Z geri alır).
    /// </summary>
    public sealed class CommandBox : UserControl
    {
        public const int MaxRecall = 20;
        private const int MaxSuggest = 5;

        private readonly RoundInputBox _input = new RoundInputBox { PlaceholderText = UiText.T("history.commandHint"), AccessibleName = UiText.T("history.commandBox") };
        private readonly RoundButton _run = new RoundButton { Text = UiText.T("history.run"), AccessibleName = UiText.T("history.runName") };
        private readonly Label _suggest = new Label { AutoSize = false, AutoEllipsis = true, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        private readonly Label _result = new Label { AutoSize = false, AutoEllipsis = true, TextAlign = System.Drawing.ContentAlignment.TopLeft };
        private readonly List<string> _recall = new List<string>();
        private int _recallIndex;          // _recall.Count = "yeni satır" (geçmişte gezmiyor)
        private string _draft = "";        // gezmeye başlarken yazılmakta olan satır
        private EditorSession _session;
        private bool _setting;             // koddan metin atanıyor: tamamlama listesi yenilenmesin
        private List<string> _matches = new List<string>();
        private int _matchCycle;

        public CommandBox()
        {
            _run.Width = UiTheme.ButtonWidth * 3 / 4;
            _run.Dock = DockStyle.Right;
            _run.Click += (s, e) => Run();
            var row = new Panel { Dock = DockStyle.Top, Height = UiTheme.ControlHeight };
            var gap = new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 };
            _input.Dock = DockStyle.Fill;
            row.Controls.Add(_input);
            row.Controls.Add(gap);
            row.Controls.Add(_run);

            _suggest.Dock = DockStyle.Top;
            _suggest.Height = UiTheme.RowHeight * 2 / 3;
            _suggest.ForeColor = UiTheme.MutedText;
            _suggest.Font = UiTheme.CaptionFont;
            _result.Dock = DockStyle.Fill;
            _result.Font = UiTheme.BodyFont;

            Controls.Add(_result);
            Controls.Add(_suggest);
            Controls.Add(row);
            Height = UiTheme.ControlHeight + _suggest.Height + UiTheme.RowHeight * 2 + UiTheme.Space1;

            _input.TextChanged += (s, e) => { if (!_setting) { _matchCycle = 0; UpdateSuggestions(); } };
            _input.InnerTextBox.KeyDown += OnInputKeyDown;
            UpdateSuggestions();
        }

        public void Attach(EditorSession session)
        {
            _session = session;
        }

        public RoundInputBox Input { get { return _input; } }
        public RoundButton RunButton { get { return _run; } }
        public Label ResultLabel { get { return _result; } }
        public string ResultText { get { return _result.Text; } }
        /// <summary>Son sonuç hata mıydı (true = kırmızı, false = yeşil ✓, null = henüz sonuç yok).</summary>
        public bool? ResultIsError { get; private set; }
        /// <summary>Şu anki tamamlama önerileri (komut adı yazılırken; en çok 5).</summary>
        public IReadOnlyList<string> Suggestions { get { return _matches; } }
        public string SuggestionText { get { return _suggest.Text; } }
        /// <summary>Son 20 komut (en eski → en yeni).</summary>
        public IReadOnlyList<string> Recall { get { return _recall; } }


        // ---------------------------------------------------------------- Çalıştırma

        /// <summary>Kutudaki metni çalıştırır. Başarı: kutu temizlenir; hata: metin kalır (düzeltilsin).</summary>
        public void Run()
        {
            string text = _input.Text.Trim();
            if (text.Length == 0 || _session == null) return;
            CommandResult r = _session.ExecuteLine(text);
            if (r.Ok)
            {
                string shown = r.CreatedIds.Count > 0 ? " → " + string.Join(", ", r.CreatedIds) : "";
                ShowResult("✓ " + CommandName(text) + shown + (r.Warnings.Count > 0 ? UiText.F("history.warning", EngineText.Warnings(r)[0]) : ""), false);
                Remember(text);
                SetText("");
            }
            else
            {
                EngineError e = r.Errors[0];
                ShowResult(EngineText.Message(e) + (string.IsNullOrEmpty(e.Hint) ? "" : " " + EngineText.Hint(e)), true);
                Remember(text);
            }
            _recallIndex = _recall.Count;
            _input.Focus();
        }

        private void ShowResult(string text, bool error)
        {
            _result.Text = text;
            _result.ForeColor = error ? UiTheme.Danger : UiTheme.Success;
            ResultIsError = error;
        }

        /// <summary>Sonuç satırında gösterilecek komut adı (yalnız görüntü için).</summary>
        private static string CommandName(string text)
        {
            if (text.StartsWith("[", StringComparison.Ordinal)) return "batch";
            if (text.StartsWith("{", StringComparison.Ordinal))
            {
                try { JToken c = JObject.Parse(text)["command"]; if (c != null) return (string)c; }
                catch (Exception) { }
                return "komut";
            }
            int sp = text.IndexOf(' ');
            return sp < 0 ? text : text.Substring(0, sp);
        }

        private void Remember(string text)
        {
            if (_recall.Count > 0 && _recall[_recall.Count - 1] == text) return;
            _recall.Add(text);
            if (_recall.Count > MaxRecall) _recall.RemoveAt(0);
        }

        private void SetText(string text)
        {
            _setting = true;
            try { _input.Text = text; _input.InnerTextBox.SelectionStart = text.Length; }
            finally { _setting = false; }
            UpdateSuggestions();
        }

        // ---------------------------------------------------------------- Klavye

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (HandleKey(e.KeyCode)) { e.Handled = true; e.SuppressKeyPress = true; }
        }

        /// <summary>Enter, Yukarı, Aşağı, Tab: işlendiyse true. (Tab, kutu odaktayken ProcessCmdKey ile de gelir.)</summary>
        public bool HandleKey(Keys key)
        {
            switch (key)
            {
                case Keys.Enter: Run(); return true;
                case Keys.Up: RecallStep(-1); return true;
                case Keys.Down: RecallStep(1); return true;
                case Keys.Tab: return AcceptSuggestion();
            }
            return false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Tab normalde odağı bir sonraki kontrole taşır; komut kutusu odaktayken ad tamamlar
            if (keyData == Keys.Tab && _input.InnerTextBox.Focused && _matches.Count > 0) return AcceptSuggestion();
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void RecallStep(int delta)
        {
            if (_recall.Count == 0) return;
            if (_recallIndex >= _recall.Count) _draft = _input.Text;   // gezmeye başlıyor: yazılanı sakla
            int next = Math.Max(0, Math.Min(_recall.Count, _recallIndex + delta));
            _recallIndex = next;
            SetText(next >= _recall.Count ? _draft : _recall[next]);
        }

        // ---------------------------------------------------------------- Tamamlama

        /// <summary>Yazılan ilk sözcük (boşluğa kadar) komut adına benziyorsa öneriler; boşluk ya da JSON başladıysa öneri yok.</summary>
        private void UpdateSuggestions()
        {
            string t = _input.Text.TrimStart();
            _matches = new List<string>();
            if (t.Length > 0 && t.IndexOf(' ') < 0 && t[0] != '{' && t[0] != '[')
            {
                IEnumerable<string> all = CommandRegistry.All.Select(c => c.Name);
                _matches = all.Where(n => n.StartsWith(t, StringComparison.OrdinalIgnoreCase)).ToList();
                if (_matches.Count == 0) _matches = all.Where(n => n.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (_matches.Count > MaxSuggest) _matches = _matches.GetRange(0, MaxSuggest);
            }
            _suggest.Text = _matches.Count == 0 ? "" : UiText.F("history.tabComplete", string.Join("   ", _matches));
        }

        /// <summary>Tab: ilk öneriyi yazar (zaten yazılıysa sıradakine geçer) .</summary>
        private bool AcceptSuggestion()
        {
            if (_matches.Count == 0) return false;
            string typed = _input.Text.TrimStart();
            int idx = _matchCycle % _matches.Count;
            if (string.Equals(typed, _matches[idx], StringComparison.Ordinal) && _matches.Count > 1) idx = (idx + 1) % _matches.Count;
            string pick = _matches[idx];
            // Tamamlama yazıyı değiştirir ama öneri listesi eski aramayla kalır (Tab tekrar basılınca sıradakine geçilir)
            var keep = new List<string>(_matches);
            _setting = true;
            try { _input.Text = pick; _input.InnerTextBox.SelectionStart = pick.Length; }
            finally { _setting = false; }
            _matches = keep;
            _matchCycle = idx;
            return true;
        }
    }
}
