using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace MyProject.UI.Effects
{
    /// <summary>Renklendirilecek tek bir aralık: metinde nereden başlar, kaç karakter, hangi renk.</summary>
    internal struct ColorSpan
    {
        public int Start;
        public int Length;
        public Color Color;
    }

    /// <summary>
    /// SkSL efekt metnini TARAYIP renklendirilecek aralıkları üretir (saf metin işi, kontrol yok).
    /// Mantık: tek bir düzenli ifade metni soldan sağa gezer; her eşleşme bir "jeton"dur (yorum, sayı, anahtar sözcük).
    /// Yorumun içinde ayrıca "@label @min …" işaretleri aranır. Rengi burada seçeriz ama BOYAMAYIZ: boyamak CodeEditorBox'ın işi.
    /// </summary>
    internal static class CodeSyntax
    {
        // Sıra önemli: önce yorum (içindeki sayı/sözcük boyanmasın), sonra sayı, en son anahtar sözcük.
        // Yorum: "//" satır sonuna kadar ya da "/* ... */" (kapanmamışsa metnin sonuna kadar).
        // Sayı: "12", "40.0", ".5", "1e-3", "0.5f"; harf/rakam/alt çizgiden hemen sonra gelen rakam (p2, float2) sayı değil.
        private static readonly Regex Tokens = new Regex(
            @"(?<comment>//[^\n]*|/\*.*?(?:\*/|\z))"
            + @"|(?<number>(?<![A-Za-z0-9_.])(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?[fh]?(?![A-Za-z0-9_]))"
            + @"|(?<keyword>\b(?:uniform|half4|float|float2|float3|half3|int|bool|return|if|else|for|const)\b)",
            RegexOptions.Singleline | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // Efekt dosyasındaki parametre işaretleri (docs\EFEKT_YAZMA.md): yorumun içinde vurgulanır
        private static readonly Regex Markers = new Regex(@"@(?:label|min|max|default|unit|desc|color)\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>Metindeki renkli aralıklar. Sıra: bir yorum aralığı, ardından içindeki işaretler (üstüne yeniden boyar).</summary>
        public static List<ColorSpan> Scan(string text)
        {
            var spans = new List<ColorSpan>();
            if (string.IsNullOrEmpty(text)) return spans;
            foreach (Match m in Tokens.Matches(text))
            {
                if (m.Groups["comment"].Success)
                {
                    spans.Add(new ColorSpan { Start = m.Index, Length = m.Length, Color = UiTheme.MutedText });
                    foreach (Match mark in Markers.Matches(m.Value))
                        spans.Add(new ColorSpan { Start = m.Index + mark.Index, Length = mark.Length, Color = UiTheme.Accent });
                }
                else if (m.Groups["number"].Success)
                    spans.Add(new ColorSpan { Start = m.Index, Length = m.Length, Color = UiTheme.Success });
                else
                    spans.Add(new ColorSpan { Start = m.Index, Length = m.Length, Color = UiTheme.Warning });
            }
            return spans;
        }
    }

    /// <summary>
    /// Satır numaralı kod kutusu: solda numara sütunu (geçerli satırın numarası SurfaceHover bantlı), sağda tek aralıklı yazı tipiyle düz metin.
    /// Tab = 4 boşluk, sözcük kaydırma yok. Yazmayı bıraktıktan SyntaxDelayMs sonra basit sözdizimi renklendirmesi yapılır
    /// (yorum, @işaretler, anahtar sözcük, sayı); SyntaxMaxLines satırdan uzun metin renklendirilmez.
    ///
    /// GERİ AL YIĞINI: RichTextBox'ta renk değişimi de "geri alınabilir işlem" sayılır; renklendirmeyi kullanıcının düzenlemesinin
    /// arasına karıştırırsak Ctrl+Z yazıyı değil rengi geri alır. Çözüm: renklendirirken RichEdit'in TOM arayüzünde
    /// ITextDocument.Undo(tomSuspend) ile geri alma KAYDINI askıya alırız, bitince tomResume ile sürdürürüz. Böylece yığında yalnız
    /// kullanıcının düzenlemeleri kalır. TOM alınamazsa (beklenmez) yığını bozmamak için renklendirme hiç yapılmaz.
    /// İş mantığı yok: yalnız metin ve satır konumu verir.
    /// </summary>
    public class CodeEditorBox : UserControl
    {
        private readonly RichTextBox _text = new RichTextBox();
        private readonly Panel _gutter = new Panel();
        private readonly Timer _syntaxTimer = new Timer { Interval = UiTheme.SyntaxDelayMs };
        private bool _busy;            // renklendirme sürerken: metin/seçim olayları kullanıcı eylemi değildir
        private bool _hasColors;       // metinde bizim verdiğimiz renkler var (uzun metne geçince temizlenir)

        public CodeEditorBox()
        {
            _text.Dock = DockStyle.Fill;
            _text.Font = UiTheme.MonoFont;
            _text.WordWrap = false;
            _text.AcceptsTab = true;
            _text.DetectUrls = false;
            _text.ScrollBars = RichTextBoxScrollBars.Both;
            _text.BorderStyle = BorderStyle.None;
            _text.BackColor = UiTheme.InputBackground;
            _text.ForeColor = UiTheme.Text;
            _text.HideSelection = false;   // odak başka yere geçse de seçili satır (GoToLine) görünür kalır

            _gutter.Dock = DockStyle.Left;
            _gutter.Width = UiTheme.GutterWidth;
            _gutter.BackColor = UiTheme.GutterBackground;
            _gutter.Paint += (s, e) => PaintGutter(e.Graphics);

            Controls.Add(_text);
            Controls.Add(_gutter);   // Left sonra eklenir: Fill'in solunda durur

            _text.TextChanged += (s, e) => OnTextChangedInside();
            _text.VScroll += (s, e) => _gutter.Invalidate();
            _text.SelectionChanged += (s, e) => OnCaretMoved();
            _text.KeyDown += OnKeyDownInside;
            _text.Resize += (s, e) => _gutter.Invalidate();
            _text.FontChanged += (s, e) => _gutter.Invalidate();

            _syntaxTimer.Tick += (s, e) => { _syntaxTimer.Stop(); HighlightNow(); };
            UiTheme.ThemeChanged += OnThemeChanged;
        }

        /// <summary>Metin değişti (yazma, yapıştırma ya da Text atama). Renklendirmenin kendi değişiklikleri sayılmaz.</summary>
        public event EventHandler CodeChanged;

        /// <summary>İmleç başka satıra geçti ya da taşındı.</summary>
        public event EventHandler CaretMoved;

        public string Code
        {
            get { return _text.Text; }
            set
            {
                _text.Text = value ?? "";
                _text.ClearUndo();      // koddan atanan metin kullanıcı düzenlemesi değil: Ctrl+Z onu "boşluğa" geri almasın
                _hasColors = false;
            }
        }

        /// <summary>İç RichTextBox (test ve odak için).</summary>
        public RichTextBox InnerTextBox { get { return _text; } }

        /// <summary>Son HighlightNow çağrısının süresi (ms), atlandıysa da ölçülür.</summary>
        public double LastHighlightMs { get; private set; }

        /// <summary>Son HighlightNow renklendirdi mi (false: uzun metin atlandı ya da TOM yok).</summary>
        public bool LastHighlightApplied { get; private set; }

        /// <summary>İmlecin bulunduğu 1 tabanlı satır.</summary>
        public int CaretLine
        {
            get { return _text.GetLineFromCharIndex(_text.SelectionStart) + 1; }
        }

        /// <summary>Metindeki satır sayısı (boş metin = 1).</summary>
        public int LineCount
        {
            get { return _text.GetLineFromCharIndex(_text.TextLength) + 1; }
        }

        /// <summary>İmleci 1 tabanlı satırın başına götürür ve satırı seçer. Aralık dışı satır en yakın uca çekilir.</summary>
        public void GoToLine(int line)
        {
            int index = Math.Max(0, Math.Min(LineCount, line) - 1);
            int start = _text.GetFirstCharIndexFromLine(index);
            if (start < 0) return;
            int end = index + 1 < LineCount ? _text.GetFirstCharIndexFromLine(index + 1) - 1 : _text.TextLength;
            _text.Select(start, Math.Max(0, end - start));
            _text.ScrollToCaret();
            _text.Focus();
        }

        /// <summary>Kod kutusunun kendisi (odak/klavye için).</summary>
        public new bool Focus()
        {
            return _text.Focus();
        }

        private void OnTextChangedInside()
        {
            if (_busy) return;
            _gutter.Invalidate();
            _syntaxTimer.Stop();
            _syntaxTimer.Start();
            var handler = CodeChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void OnCaretMoved()
        {
            if (_busy) return;
            _gutter.Invalidate();
            var handler = CaretMoved;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            HighlightNow();   // ThemeApplier taban yazı rengini değiştirdi; renkli aralıklar yeni temanın renkleriyle yeniden boyanır
        }

        /// <summary>Tab tuşu: sekme karakteri yerine 4 boşluk.</summary>
        private void OnKeyDownInside(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Tab && !e.Control && !e.Alt)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                _text.SelectedText = new string(' ', UiTheme.CodeTabSpaces);
            }
        }

        /// <summary>Görünen satırların numaralarını, kod satırlarının yüksekliğine hizalı çizer; geçerli satırın bandı SurfaceHover.</summary>
        private void PaintGutter(Graphics g)
        {
            int first = _text.GetLineFromCharIndex(_text.GetCharIndexFromPosition(new Point(0, 0)));
            int last = LineCount - 1;
            var flags = TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.NoPadding;
            int lineHeight = _text.Font.Height;
            int caretLine = CaretLine - 1;
            for (int i = first; i <= last; i++)
            {
                int start = _text.GetFirstCharIndexFromLine(i);
                if (start < 0) break;
                int y = _text.GetPositionFromCharIndex(start).Y;
                if (y > _gutter.Height) break;
                if (i == caretLine)
                    using (var band = new SolidBrush(UiTheme.SurfaceHover))
                        g.FillRectangle(band, 0, y, _gutter.Width, lineHeight);
                var rect = new Rectangle(0, y, _gutter.Width - UiTheme.SmallGap, lineHeight);
                TextRenderer.DrawText(g, (i + 1).ToString(), i == caretLine ? UiTheme.BoldFont : _text.Font, rect, i == caretLine ? UiTheme.Text : UiTheme.GutterText, flags);
            }
        }

        // ---------------------------------------------------------------- Sözdizimi renklendirme

        /// <summary>
        /// Renklendirmeyi hemen yapar. Metin SyntaxMaxLines satırdan uzunsa yapmaz (varsa eski renkleri siler). Yazıyı, imleci, seçimi,
        /// kaydırmayı ve geri al yığınını DEĞİŞTİRMEZ (yalnız karakter renkleri). Renklendirdiyse true.
        /// </summary>
        public bool HighlightNow()
        {
            var sw = Stopwatch.StartNew();
            bool applied = false;
            try
            {
                if (!_text.IsHandleCreated) return false;
                string text = _text.Text;
                if (CountLines(text) > UiTheme.SyntaxMaxLines)
                {
                    if (_hasColors) { applied = Paint(new List<ColorSpan>()); _hasColors = false; }
                    applied = false;
                    return false;
                }
                applied = Paint(CodeSyntax.Scan(text));
                _hasColors = applied;
                return applied;
            }
            finally
            {
                sw.Stop();
                LastHighlightMs = sw.Elapsed.TotalMilliseconds;
                LastHighlightApplied = applied;
            }
        }

        private static int CountLines(string text)
        {
            int lines = 1;
            for (int i = 0; i < text.Length; i++) if (text[i] == '\n') lines++;
            return lines;
        }

        /// <summary>Önce her şeyi taban yazı rengine, sonra aralıkları kendi renklerine boyar.</summary>
        private bool Paint(List<ColorSpan> spans)
        {
            IntPtr h = _text.Handle;
            object doc = RichEdit.OpenTextDocument(h);
            if (doc == null) return false;   // geri alma askıya alınamıyorsa yığını bozmamak için boyama
            _busy = true;
            RichEdit.CharRange savedSel;
            RichEdit.Point savedScroll;
            RichEdit.GetSelection(h, out savedSel);
            RichEdit.GetScroll(h, out savedScroll);
            RichEdit.SetRedraw(h, false);
            RichEdit.SuspendUndo(doc);
            try
            {
                RichEdit.SetColor(h, 0, -1, UiTheme.Text);            // -1 = tüm metin
                foreach (ColorSpan s in spans)
                    RichEdit.SetColor(h, s.Start, s.Start + s.Length, s.Color);
            }
            finally
            {
                RichEdit.SetSelection(h, ref savedSel);
                RichEdit.SetScroll(h, ref savedScroll);
                RichEdit.ResumeUndo(doc);
                RichEdit.Release(doc);
                RichEdit.SetRedraw(h, true);
                _busy = false;
                _text.Invalidate();
                _gutter.Invalidate();
            }
            return true;
        }

        /// <summary>Metindeki bir karakterin şimdiki rengi (test için). Seçimi geçici değiştirir, sonra geri koyar.</summary>
        public Color ColorAt(int index)
        {
            IntPtr h = _text.Handle;
            RichEdit.CharRange saved;
            RichEdit.GetSelection(h, out saved);
            _busy = true;
            try
            {
                var one = new RichEdit.CharRange { Min = index, Max = index + 1 };
                RichEdit.SetSelection(h, ref one);
                return RichEdit.GetSelectionColor(h);
            }
            finally
            {
                RichEdit.SetSelection(h, ref saved);
                _busy = false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UiTheme.ThemeChanged -= OnThemeChanged;
                _syntaxTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// RichEdit'e doğrudan mesajlar: seçim aralığına renk vermek (RichTextBox.SelectionColor'dan hızlı: her çağrıda biçim sorgusu yok),
    /// kaydırma konumu, yeniden çizim kilidi ve TOM (ITextDocument) ile geri almayı askıya alma.
    /// </summary>
    internal static class RichEdit
    {
        private const int WM_SETREDRAW = 0x000B;
        private const int WM_USER = 0x0400;
        private const int EM_EXGETSEL = WM_USER + 52;
        private const int EM_EXSETSEL = WM_USER + 55;
        private const int EM_GETCHARFORMAT = WM_USER + 58;
        private const int EM_GETOLEINTERFACE = WM_USER + 60;
        private const int EM_SETCHARFORMAT = WM_USER + 68;
        private const int EM_GETSCROLLPOS = WM_USER + 221;
        private const int EM_SETSCROLLPOS = WM_USER + 222;
        private const int SCF_SELECTION = 0x0001;
        private const int SCF_ALL = 0x0004;
        private const uint CFM_COLOR = 0x40000000;
        private const int TomSuspend = -9999995;   // ITextDocument.Undo(tomSuspend): geri alma kaydını durdur
        private const int TomResume = -9999994;    // ITextDocument.Undo(tomResume): sürdür

        [StructLayout(LayoutKind.Sequential)]
        public struct CharRange { public int Min; public int Max; }

        [StructLayout(LayoutKind.Sequential)]
        public struct Point { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CharFormat
        {
            public int Size;
            public uint Mask;
            public uint Effects;
            public int Height;
            public int Offset;
            public int TextColor;
            public byte CharacterSet;
            public byte PitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string FaceName;
        }

        /// <summary>tom.h ITextDocument: yalnız Undo'ya kadar olan sıra önemli (COM çağrıyı sıra numarasıyla yapar).</summary>
        [ComImport, Guid("8CC497C0-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface ITextDocument
        {
            [PreserveSig] int GetName([MarshalAs(UnmanagedType.BStr)] out string name);
            [PreserveSig] int GetSelection(out IntPtr selection);
            [PreserveSig] int GetStoryCount(out int count);
            [PreserveSig] int GetStoryRanges(out IntPtr ranges);
            [PreserveSig] int GetSaved(out int saved);
            [PreserveSig] int SetSaved(int saved);
            [PreserveSig] int GetDefaultTabStop(out float tab);
            [PreserveSig] int SetDefaultTabStop(float tab);
            [PreserveSig] int New();
            [PreserveSig] int Open(IntPtr file, int flags, int codePage);
            [PreserveSig] int Save(IntPtr file, int flags, int codePage);
            [PreserveSig] int Freeze(out int count);
            [PreserveSig] int Unfreeze(out int count);
            [PreserveSig] int BeginEditCollection();
            [PreserveSig] int EndEditCollection();
            [PreserveSig] int Undo(int count, out int done);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref CharRange lParam);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref Point lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref CharFormat lParam);

        public static void SetRedraw(IntPtr h, bool on) { SendMessage(h, WM_SETREDRAW, on ? (IntPtr)1 : IntPtr.Zero, IntPtr.Zero); }

        public static void GetSelection(IntPtr h, out CharRange r) { r = new CharRange(); SendMessage(h, EM_EXGETSEL, IntPtr.Zero, ref r); }
        public static void SetSelection(IntPtr h, ref CharRange r) { SendMessage(h, EM_EXSETSEL, IntPtr.Zero, ref r); }
        public static void GetScroll(IntPtr h, out Point p) { p = new Point(); SendMessage(h, EM_GETSCROLLPOS, IntPtr.Zero, ref p); }
        public static void SetScroll(IntPtr h, ref Point p) { SendMessage(h, EM_SETSCROLLPOS, IntPtr.Zero, ref p); }

        /// <summary>[start, end) aralığının yazı rengini ayarlar; end = -1 ise tüm metin (seçimi kullanmadan).</summary>
        public static void SetColor(IntPtr h, int start, int end, Color color)
        {
            var cf = new CharFormat { Mask = CFM_COLOR, Effects = 0, TextColor = ColorTranslator.ToWin32(color), FaceName = "" };
            cf.Size = Marshal.SizeOf(typeof(CharFormat));
            if (end < 0)
            {
                SendMessage(h, EM_SETCHARFORMAT, (IntPtr)SCF_ALL, ref cf);
                return;
            }
            var range = new CharRange { Min = start, Max = end };
            SendMessage(h, EM_EXSETSEL, IntPtr.Zero, ref range);
            SendMessage(h, EM_SETCHARFORMAT, (IntPtr)SCF_SELECTION, ref cf);
        }

        public static Color GetSelectionColor(IntPtr h)
        {
            var cf = new CharFormat { Mask = CFM_COLOR, FaceName = "" };
            cf.Size = Marshal.SizeOf(typeof(CharFormat));
            SendMessage(h, EM_GETCHARFORMAT, (IntPtr)SCF_SELECTION, ref cf);
            return ColorTranslator.FromWin32(cf.TextColor);
        }

        /// <summary>RichEdit'in ITextDocument'ını alır (alınamazsa null).</summary>
        public static object OpenTextDocument(IntPtr h)
        {
            // EM_GETOLEINTERFACE: işaretçiyi lParam'ın gösterdiği yere yazar (dönüş değeri yalnız başarı bayrağıdır)
            IntPtr ole = IntPtr.Zero;
            IntPtr ok = SendMessage(h, EM_GETOLEINTERFACE, IntPtr.Zero, ref ole);
            if (ok == IntPtr.Zero || ole == IntPtr.Zero) return null;
            try
            {
                return Marshal.GetObjectForIUnknown(ole) as ITextDocument;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                Marshal.Release(ole);   // EM_GETOLEINTERFACE bir başvuru ekler; RCW kendi başvurusunu tutuyor
            }
        }

        public static void SuspendUndo(object doc) { int done; ((ITextDocument)doc).Undo(TomSuspend, out done); }
        public static void ResumeUndo(object doc) { int done; ((ITextDocument)doc).Undo(TomResume, out done); }
        public static void Release(object doc) { Marshal.ReleaseComObject(doc); }
    }
}
