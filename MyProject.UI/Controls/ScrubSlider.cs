using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// "Kaydırma alanı" (Blender/Figma tarzı): satırın TAMAMI kontroldür — NumberBox + ok düğmeleri ve ayrı kaydırıcı yerine.
    /// Solda etiket, sağda değer + birim; zeminde değer oranında Accent (%25) dolgu.
    ///
    /// SÜRÜKLEME: fare basılıyken ≥ 3 px yatay kayma = sürükleme. Değer değişimi = Δpx × (max − min) / genişlik
    /// (satırın bir ucundan öbürüne sürüklemek tüm aralığı gezer). Shift = 1/10 hassasiyet, Ctrl = adıma yapıştır.
    /// "SONSUZ SÜRÜKLEME": sürüklerken imleç gizlenir ve her harekette ekrandaki imleç basılan noktaya geri konur; değer
    /// yalnız iki fare mesajı arasındaki farktan (Δpx) hesaplandığı için fare ekran kenarına hiç varmaz, sürükleme hiç bitmez.
    ///
    /// Sürüklemeden tıklama ya da çift tık = yazma kipi (Enter kaydeder, Esc vazgeçer, "," ve "." ondalık). Sağ tık menüsü:
    /// Varsayılana dön / Değeri kopyala. Ctrl+tekerlek = adım; çıplak tekerlek değeri DEĞİŞTİRMEZ (paneli kaydırır).
    ///
    /// İKİ SATIRLI görünüm (Stacked, G98 Aşama 2; editörün sağ paneli): üstte ad ve değer, altta ince çizgi + topuz. Sürükleme her yerde aynıdır; ada ya da
    /// değere tık yazma kipini açar, ince çizgiye tık değeri oraya taşır, değer sütunu dışında çift tık varsayılana döndürür.
    /// Klavye: ←/→ adım, Shift ile ×10. ValueChanged canlı, ValueCommitted bırakınca / Enter'da (ModernSlider ile aynı anlam).
    /// </summary>
    [DefaultEvent("ValueChanged")]
    public class ScrubSlider : Control, IThemeAware
    {
        private const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_MOUSEWHEEL = 0x020A;
        private const int MK_SHIFT = 0x0004, MK_CONTROL = 0x0008;
        private const TextFormatFlags TextFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
            | TextFormatFlags.VerticalCenter;

        private readonly ToolTip _tip = new ToolTip();
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();
        private EditBox _edit;

        private double _min;
        private double _max = 100;
        private double _softMax = double.NaN;
        private double _softMin = double.NaN;
        private double _mark = double.NaN;
        private bool _stacked, _percent;
        private int _topReserve;
        private bool _hoverValue;
        private double _value;
        private double _default;
        private double _step = 1;
        private int _decimals = 2;
        private bool _isInteger;
        private string _unit = string.Empty;
        private string _label = string.Empty;
        private string _description = string.Empty;
        private double _preview = double.NaN;

        private bool _hover;
        private bool _down;          // sol tuş basılı (henüz sürükleme olmayabilir)
        private bool _dragging;      // eşik aşıldı: sürükleniyor
        private Point _downPoint;
        private int _lastX;
        private double _raw;         // sürüklerken yuvarlanmamış değer (küçük adımlar kaybolmasın)
        private bool _cursorHidden;
        private bool _ending;        // EndEdit içinde (odak kayması LostFocus'la yeniden girmesin)
        private bool _jumped;        // çizgiye basınca değer oraya taşındı: bırakınca yazma kipi açılmaz, değer kesinleşir
        private int _msgKeys;        // son fare mesajındaki tuş durumu (wParam: MK_SHIFT / MK_CONTROL)

        public event EventHandler ValueChanged;
        public event EventHandler ValueCommitted;
        /// <summary>Kullanıcı kontrolle etkileşime başladı (fare basıldı / yazma kipi / tuş): süpürme gibi geçici gösterimler durur.</summary>
        public event EventHandler InteractionStarted;

        public ScrubSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
            TabStop = true;
            Cursor = Cursors.SizeWE;
            Font = UiTheme.BodyFont;
            AccessibleRole = AccessibleRole.Slider;

            var reset = new ToolStripMenuItem(UiText.T("scrub.reset"));
            reset.Click += (s, e) => ResetToDefault();
            var copy = new ToolStripMenuItem(UiText.T("scrub.copy"));
            copy.Click += (s, e) => CopyValue();
            _menu.Items.Add(reset);
            _menu.Items.Add(copy);
            ThemeToolStripRenderer.Style(_menu);
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.ScrubHeight); } }

        // ---------------------------------------------------------------- Özellikler

        [DefaultValue(0.0)]
        public double Minimum { get { return _min; } set { _min = value; if (_max < _min) _max = _min; SetValueCore(_value, false); Invalidate(); } }

        [DefaultValue(100.0)]
        public double Maximum { get { return _max; } set { _max = value; if (_min > _max) _min = _max; SetValueCore(_value, false); Invalidate(); } }

        /// <summary>
        /// Sürükleme ölçeği ve dolgu için "yumuşak" üst sınır (NaN = Maximum). Ör. zarf süresi en çok 60000 ms olabilir ama
        /// satırı sürüklemek 0–2000 ms'yi gezsin: yazarak Maximum'a kadar çıkılır.
        /// </summary>
        [DefaultValue(double.NaN)]
        public double SoftMaximum { get { return _softMax; } set { _softMax = value; Invalidate(); } }

        /// <summary>Olağan aralığın alt ucu (NaN = Minimum): çizgi ve sürükleme bu uçtan başlar; yazarak Minimum'a kadar inilir.</summary>
        [DefaultValue(double.NaN)]
        public double SoftMinimum { get { return _softMin; } set { _softMin = value; Invalidate(); } }

        /// <summary>Çizgi üstünde küçük çentikle işaretlenen değer (NaN = yok): Güç'te 1 = %100, "olağan" yer.</summary>
        [DefaultValue(double.NaN)]
        public double Mark { get { return _mark; } set { _mark = value; Invalidate(); } }

        /// <summary>true: değer 100 ile çarpılıp yazılır ve öyle okunur (0,98 → "98 %"); Value'nun kendisi değişmez.</summary>
        [DefaultValue(false)]
        public bool Percent { get { return _percent; } set { _percent = value; if (value) _unit = "%"; Invalidate(); } }

        /// <summary>İki satırlı görünüm (yükseklik UiTheme.ScrubStackedHeight). Satır sınıfları açar; pencerelerdeki tek satırlı hâl değişmez.</summary>
        [DefaultValue(false)]
        public bool Stacked
        {
            get { return _stacked; }
            set { if (_stacked == value) return; _stacked = value; Height = value ? UiTheme.ScrubStackedHeight : UiTheme.ScrubHeight; Invalidate(); }
        }

        /// <summary>Stacked: üst satırda değerin soluna konan düğmelerin kapladığı genişlik; ad oraya taşmaz.</summary>
        [DefaultValue(0)]
        public int TopReserve { get { return _topReserve; } set { if (_topReserve == value) return; _topReserve = value; Invalidate(); } }

        /// <summary>Stacked: sağdaki değer sütununun genişliği (satırlar arasında aynı hizada dursun diye en az ScrubValueWidth).</summary>
        [Browsable(false)]
        public int ValueColumnWidth
        {
            get
            {
                double top = double.IsNaN(_softMax) ? _max : _softMax;
                string sample = Format(Math.Abs(top) >= Math.Abs(_min) ? top : _min) + (_unit.Length > 0 ? " " + _unit : "");
                return Math.Max(UiTheme.ScrubValueWidth, Math.Min(UiTheme.ScrubValueWidth * 3 / 2, TextRenderer.MeasureText(sample, Font, new Size(int.MaxValue, Height), TextFlags).Width + UiTheme.Space1));
            }
        }

        /// <summary>Şimdiki değer; [Minimum, Maximum] aralığına kırpılır ve Decimals basamağa yuvarlanır.</summary>
        [DefaultValue(0.0)]
        public double Value
        {
            get { return _value; }
            set { SetValueCore(value, true); }
        }

        /// <summary>Sağ tık "Varsayılana dön" değeri.</summary>
        [DefaultValue(0.0)]
        public double DefaultValue { get { return _default; } set { _default = value; _hasDefault = true; } }
        private bool _hasDefault;     // varsayılanı bildirilmemiş ayarda (başlangıç, süre) çift tık sıfırlamaz

        /// <summary>Klavye / Ctrl+tekerlek adımı; Ctrl+sürükleme bu adıma yapıştırır.</summary>
        [DefaultValue(1.0)]
        public double Step { get { return _step; } set { _step = value > 0 ? value : 1; } }

        [DefaultValue(2)]
        public int Decimals { get { return _decimals; } set { _decimals = Math.Max(0, Math.Min(6, value)); SetValueCore(_value, false); Invalidate(); } }

        /// <summary>Tamsayı değer (ms, tohum): Decimals yok sayılır.</summary>
        [DefaultValue(false)]
        public bool IsInteger { get { return _isInteger; } set { _isInteger = value; SetValueCore(_value, false); Invalidate(); } }

        /// <summary>Değerin sağındaki birim ("ms", "px"); MutedText ile çizilir.</summary>
        [DefaultValue("")]
        public string Unit { get { return _unit; } set { _unit = value ?? string.Empty; Invalidate(); } }

        /// <summary>Soldaki etiket; erişilebilirlik adı da budur. Sığmazsa "…" ile kısalır, tamamı ipucunda.</summary>
        [DefaultValue("")]
        public string Label
        {
            get { return _label; }
            set { _label = value ?? string.Empty; AccessibleName = _label; UpdateTip(); Invalidate(); }
        }

        /// <summary>İpucunda etiketin altında görünen açıklama.</summary>
        [DefaultValue("")]
        public string Description { get { return _description; } set { _description = value ?? string.Empty; UpdateTip(); } }

        /// <summary>
        /// Geçici gösterim değeri (NaN = yok): Value'yu DEĞİŞTİRMEDEN ekranda bu değer yazılır ve dolgu buna göre çizilir
        /// ("Göster" süpürmesi sırasında). Olay tetiklemez.
        /// </summary>
        [Browsable(false)]
        public double PreviewValue { get { return _preview; } set { _preview = value; Invalidate(); } }

        /// <summary>Kullanıcı şu an sürüklüyor mu?</summary>
        [Browsable(false)]
        public bool IsDragging { get { return _dragging; } }

        /// <summary>Yazma kipinde mi (iç metin kutusu açık)?</summary>
        [Browsable(false)]
        public bool IsEditing { get { return _edit != null && _edit.Visible; } }

        /// <summary>Yazma kipindeki metin kutusu (yoksa null) — test için.</summary>
        [Browsable(false)]
        public TextBox EditBoxControl { get { return _edit; } }

        /// <summary>Sağ tık menüsü (test için).</summary>
        [Browsable(false)]
        public ContextMenuStrip ScrubMenu { get { return _menu; } }

        /// <summary>Ekranda yazan değer metni (birimsiz): "12,50" (Türkçe ondalık).</summary>
        [Browsable(false)]
        public string ValueText { get { return Format(double.IsNaN(_preview) ? _value : _preview); } }

        /// <summary>Sonsuz sürüklemede imlecin başlangıca kaç kez geri konduğu (test/tanı).</summary>
        [Browsable(false)]
        public int WarpCount { get; private set; }

        /// <summary>İmleç şu an sürükleme yüzünden gizli mi?</summary>
        [Browsable(false)]
        public bool CursorHidden { get { return _cursorHidden; } }

        /// <summary>Etiket çizilirken kısaldı mı ("…")? (Son çizimdeki durum.)</summary>
        [Browsable(false)]
        public bool LabelTruncated { get; private set; }

        public void ApplyTheme()
        {
            if (_edit != null) { _edit.BackColor = UiTheme.Surface; _edit.ForeColor = UiTheme.Text; }
            Invalidate();
        }

        private int Places { get { return _isInteger ? 0 : _decimals; } }

        private double Normalize(double v)
        {
            if (double.IsNaN(v)) v = _min;
            v = Math.Max(_min, Math.Min(_max, v));
            return Math.Round(v, Places, MidpointRounding.AwayFromZero);
        }

        private void SetValueCore(double v, bool raise)
        {
            double n = Normalize(v);
            if (n == _value) return;
            _value = n;
            Invalidate();
            if (!raise) return;
            var h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaiseCommitted()
        {
            var h = ValueCommitted;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaiseInteraction()
        {
            var h = InteractionStarted;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Değeri "Varsayılana dön" ile değiştirir (sağ tık menüsü).</summary>
        public void ResetToDefault()
        {
            RaiseInteraction();
            SetValueCore(_default, true);
            RaiseCommitted();
        }

        private void CopyValue()
        {
            try { Clipboard.SetText(Format(_value)); }
            catch (System.Runtime.InteropServices.ExternalException) { }   // pano başka süreçte kilitliyse sessiz geç
        }

        private string Format(double v)
        {
            return _percent ? (v * 100).ToString("F" + Math.Max(0, Places - 2), UiText.Culture) : v.ToString("F" + Places, UiText.Culture);
        }

        private void UpdateTip()
        {
            string t = _description.Length > 0 ? _label + "\n" + _description : _label;
            _tip.SetToolTip(this, t + "\n" + UiText.T("scrub.tip"));
        }

        // ---------------------------------------------------------------- Fare mesajları

        /// <summary>
        /// Tuş durumu fare mesajının kendisinden okunur (wParam'daki MK_SHIFT / MK_CONTROL): mesaj üretildiği andaki Shift/Ctrl
        /// durumunu taşır (Control.ModifierKeys "şimdiki" klavyeyi okur; gecikmeli işlenen mesajda yanlış olabilir).
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_MOUSEMOVE: case WM_LBUTTONDOWN: case WM_LBUTTONUP: case WM_LBUTTONDBLCLK: case WM_MOUSEWHEEL:
                    _msgKeys = (int)((long)m.WParam & 0xFFFF);
                    break;
            }
            if ((m.Msg == WM_PRINT || m.Msg == WM_PRINTCLIENT) && _topReserve > 0 && m.WParam != IntPtr.Zero)
            {
                // Ekran görüntüsü (DrawToBitmap, PrintWindow) pencere bölgesine bakmaz: üst satırdaki düğmelerin yeri burada da boş bırakılır
                int saved = SaveDC(m.WParam);
                ExcludeClipRect(m.WParam, Width - ValueColumnWidth - _topReserve, 0, Width - ValueColumnWidth, UiTheme.ScrubTopLine);
                base.WndProc(ref m);
                RestoreDC(m.WParam, saved);
                return;
            }
            base.WndProc(ref m);
        }

        private const int WM_PRINT = 0x0317, WM_PRINTCLIENT = 0x0318;
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern int SaveDC(IntPtr hdc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool RestoreDC(IntPtr hdc, int saved);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern int ExcludeClipRect(IntPtr hdc, int left, int top, int right, int bottom);

        private bool ShiftHeld { get { return (_msgKeys & MK_SHIFT) != 0; } }
        private bool CtrlHeld { get { return (_msgKeys & MK_CONTROL) != 0; } }

        /// <summary>Sürükleme ölçeğindeki aralık (yumuşak üst sınır varsa o).</summary>
        private double DragSpan
        {
            get
            {
                double top = double.IsNaN(_softMax) ? _max : Math.Min(_max, _softMax);
                return Math.Max(0, top - Low);
            }
        }

        /// <summary>Çizginin sol ucundaki değer.</summary>
        private double Low { get { return double.IsNaN(_softMin) ? _min : Math.Max(_min, _softMin); } }

        private float TrackLeft { get { return UiTheme.SliderThumbSize / 2f; } }
        private float TrackSpan { get { return Math.Max(1, Width - UiTheme.SliderThumbSize); } }
        private float TrackY { get { return UiTheme.ScrubTopLine + UiTheme.SliderThumbSize / 2f; } }
        private float XOf(double v)
        {
            double span = DragSpan;
            return TrackLeft + (float)(span <= 0 ? 0 : Math.Max(0, Math.Min(1, (v - Low) / span))) * TrackSpan;
        }
        private bool OverValue(Point p) { return _stacked && p.Y < UiTheme.ScrubTopLine && p.X >= Width - ValueColumnWidth; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled) return;
            if (e.Button == MouseButtons.Right) return;   // menü bırakınca açılır
            if (e.Button != MouseButtons.Left) return;
            if (IsEditing) EndEdit(e.Clicks < 2);   // çift tık varsayılana döndürecek: ilk tıkın açtığı kutu değer göndermesin
            Focus();
            RaiseInteraction();
            _down = true;
            _dragging = false;
            _downPoint = e.Location;
            _lastX = e.X;
            _raw = _value;
            _jumped = false;
            Capture = true;
            // İnce çizgiye (topuzun dışına) basmak değeri oraya taşır; bırakmadan sürüklemeye oradan devam edilir
            if (_stacked && e.Clicks < 2 && e.Y >= UiTheme.ScrubTopLine && Math.Abs(e.X - XOf(_value)) > UiTheme.SliderThumbSize / 2f + 1)
            {
                double v = Low + Math.Max(0, Math.Min(1, (e.X - TrackLeft) / TrackSpan)) * DragSpan;
                if (_step > 0) v = Low + Math.Round((v - Low) / _step) * _step;
                _raw = v;
                _jumped = true;
                SetValueCore(v, true);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_down)
            {
                bool overValue = OverValue(e.Location);
                if (!_hover || overValue != _hoverValue) { _hover = true; _hoverValue = overValue; Invalidate(); }
                return;
            }
            if (!_dragging)
            {
                if (Math.Abs(e.X - _downPoint.X) < UiTheme.ScrubDragThresholdPx) return;
                _dragging = true;   // eşik aşıldı: fark basılan noktadan sayılır (ilk 3 px de değere katılır)
                if (!_cursorHidden) { Cursor.Hide(); _cursorHidden = true; }
            }

            int dx = e.X - _lastX;
            _lastX = e.X;
            if (dx != 0 && Width > 0)
            {
                double perPx = DragSpan / Width;
                if (ShiftHeld) perPx *= UiTheme.ScrubFineFactor;
                _raw = Math.Max(_min, Math.Min(_max, _raw + dx * perPx));
                double target = _raw;
                if (CtrlHeld && _step > 0) target = _min + Math.Round((_raw - _min) / _step) * _step;
                SetValueCore(target, true);
            }
            WarpCursorBack();
        }

        /// <summary>
        /// Sonsuz sürükleme: imleci basılan noktaya geri koy, bir sonraki farkı oradan say. Windows yeni konum için bir
        /// WM_MOUSEMOVE daha gönderir; o mesajın farkı 0 olur.
        /// </summary>
        private void WarpCursorBack()
        {
            Point anchor = PointToScreen(_downPoint);
            try
            {
                if (Cursor.Position == anchor) return;
                Cursor.Position = anchor;
                // Yalnız imleç gerçekten taşındıysa farkı baştan say (giriş masaüstünde değilsek — kilit ekranı — taşınamaz;
                // o zaman sıradan sürükleme gibi davranır, fark iki katı sayılmaz)
                if (Cursor.Position == anchor) { _lastX = _downPoint.X; WarpCount++; }
            }
            catch (System.ComponentModel.Win32Exception) { }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && Enabled)
            {
                RaiseInteraction();
                _menu.Show(this, e.Location);
                return;
            }
            if (e.Button != MouseButtons.Left || !_down) return;
            bool wasDragging = _dragging;
            EndDrag();
            if (wasDragging || _jumped) RaiseCommitted();
            else if (_stacked && e.Y >= UiTheme.ScrubTopLine) return;   // topuza sürüklemeden tık: yalnız odak
            else BeginEdit();   // sürüklemeden tıklama = yazma kipi
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            if (_stacked && _hasDefault && !OverValue(e.Location)) { EndDrag(); EndEdit(false); ResetToDefault(); }
            else if (!IsEditing) BeginEdit();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && _down)
            {
                bool changed = _dragging || _jumped;
                EndDrag();
                if (changed) RaiseCommitted();
            }
        }

        private void EndDrag()
        {
            _down = false;
            _dragging = false;
            if (Capture) Capture = false;
            if (_cursorHidden) { Cursor.Show(); _cursorHidden = false; }
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover) { _hover = _hoverValue = false; Invalidate(); }
        }

        /// <summary>Ctrl+tekerlek = bir adım. Çıplak tekerlek işlenmez: mesaj ebeveyne gider ve paneli kaydırır.</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Enabled || e.Delta == 0 || !CtrlHeld) return;
            var he = e as HandledMouseEventArgs;
            if (he != null) he.Handled = true;
            RaiseInteraction();
            SetValueCore(_value + (e.Delta > 0 ? _step : -_step), true);
            RaiseCommitted();
        }

        // ---------------------------------------------------------------- Klavye

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Left || k == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            int dir = e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Left ? -1 : 0;
            if (dir != 0)
            {
                double amount = _step * (e.Shift ? UiTheme.ScrubKeyFastFactor : 1);
                RaiseInteraction();
                SetValueCore(_value + dir * amount, true);
                RaiseCommitted();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.F2)
            {
                BeginEdit();
                e.Handled = true;
            }
        }

        // ---------------------------------------------------------------- Yazma kipi

        /// <summary>Yazma kipini açar: değer kutusu seçili metinle görünür.</summary>
        public void BeginEdit()
        {
            if (!Enabled) return;
            RaiseInteraction();
            if (_edit == null)
            {
                _edit = new EditBox { BorderStyle = BorderStyle.None, Visible = false, TextAlign = HorizontalAlignment.Right };
                _edit.Font = UiTheme.BodyFont;
                _edit.Commit += (s, e) => EndEdit(true);
                _edit.Cancel += (s, e) => EndEdit(false);
                _edit.LostFocus += (s, e) => { if (_edit.Visible) EndEdit(true); };
                Controls.Add(_edit);
                ApplyTheme();
            }
            Rectangle r = ValueRect(true);
            int lineH = _stacked ? UiTheme.ScrubTopLine : Height;
            _edit.SetBounds(r.Left, (lineH - _edit.PreferredHeight) / 2, r.Width, _edit.PreferredHeight);
            _edit.Text = Format(_value);
            _edit.Visible = true;
            _edit.Focus();
            _edit.SelectAll();
            Invalidate();
        }

        /// <summary>Yazma kipini kapatır: commit true ise metin değere çevrilir (geçersizse eski değer kalır), aralık dışı sınıra kırpılır.</summary>
        public void EndEdit(bool commit)
        {
            if (_edit == null || !_edit.Visible || _ending) return;
            _ending = true;
            string text = _edit.Text;
            try
            {
                if (_edit.Focused) Focus();   // odak kontrolde kalsın (gizlenen kutu odağı sıradaki kontrole atmasın)
                _edit.Visible = false;
            }
            finally { _ending = false; }
            if (commit)
            {
                decimal parsed;
                if (NumberBox.TryParse(text, out parsed))
                {
                    SetValueCore(_percent ? (double)parsed / 100 : (double)parsed, true);
                    RaiseCommitted();
                }
            }
            Invalidate();
        }

        /// <summary>Enter / Esc'yi kendisi işleyen metin kutusu (formun AcceptButton/CancelButton'ı yakalamasın).</summary>
        private sealed class EditBox : TextBox
        {
            public event EventHandler Commit;
            public event EventHandler Cancel;

            protected override bool IsInputKey(Keys keyData)
            {
                Keys k = keyData & Keys.KeyCode;
                return k == Keys.Enter || k == Keys.Escape || base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; e.Handled = true; var h = Commit; if (h != null) h(this, EventArgs.Empty); return; }
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; e.Handled = true; var h = Cancel; if (h != null) h(this, EventArgs.Empty); return; }
                base.OnKeyDown(e);
            }
        }

        // ---------------------------------------------------------------- Çizim

        private int UnitWidth(Graphics g)
        {
            return _unit.Length == 0 ? 0 : TextRenderer.MeasureText(g, _unit, Font, new Size(int.MaxValue, Height), TextFlags).Width;
        }

        /// <summary>Değer metninin (birimsiz) dikdörtgeni; forEdit: yazma kutusu için biraz daha geniş.</summary>
        private Rectangle ValueRect(bool forEdit)
        {
            if (_stacked)
            {
                int w = ValueColumnWidth;
                return new Rectangle(Width - w + UiTheme.Space1, 0, w - UiTheme.Space1 * 2, UiTheme.ScrubTopLine);
            }
            using (Graphics g = CreateGraphics())
            {
                int unitW = UnitWidth(g);
                int right = Width - UiTheme.Space3 - (unitW > 0 ? unitW + UiTheme.Space1 : 0);
                string sample = Format(_max >= Math.Abs(_min) ? _max : _min);
                int valueW = TextRenderer.MeasureText(g, sample, Font, new Size(int.MaxValue, Height), TextFlags).Width;
                if (forEdit) valueW = Math.Max(valueW + UiTheme.Space2, Width / 3);
                valueW = Math.Min(valueW, Math.Max(0, right - UiTheme.Space3));
                return new Rectangle(right - valueW, 0, valueW, Height);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            if (_stacked) { PaintStacked(g); return; }

            var body = new RectangleF(0, 0, Width, Height);
            Color back = Enabled && (_hover || _down) ? UiTheme.SurfaceHover : UiTheme.Surface;
            if (!Enabled) back = UiTheme.Blend(UiTheme.Surface, RoundRect.ParentBack(this), 0.5);
            RoundRect.Fill(g, body, UiTheme.Radius, back);

            // Değer oranında dolgu: soldan değer kadar, yuvarlak gövdenin içine kırpılır
            double shown = double.IsNaN(_preview) ? _value : _preview;
            double span = DragSpan;
            double t = span <= 0 ? 0 : Math.Max(0, Math.Min(1, (shown - Low) / span));
            if (t > 0)
            {
                using (var path = RoundRect.Path(body, UiTheme.Radius))
                {
                    Region old = g.Clip;
                    g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Intersect);
                    Color fill = UiTheme.WithOpacity(UiTheme.Accent, Enabled ? UiTheme.ScrubFillOpacity : UiTheme.ScrubFillOpacity * UiTheme.DisabledOpacity);
                    using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, 0, 0, (float)(Width * t), Height);
                    g.Clip = old;
                }
            }
            bool focusRing = Focused && Enabled && ShowFocusCues && !IsEditing;
            Color edge = focusRing || _dragging ? UiTheme.Accent : UiTheme.Border;
            RoundRect.Stroke(g, body, UiTheme.Radius, edge, focusRing ? UiTheme.InputFocusBorderWidth : UiTheme.InputBorderWidth);

            Color text = Enabled ? UiTheme.Text : RoundButton.DisabledTextColor(UiTheme.Text, back);
            Color muted = Enabled ? UiTheme.MutedText : RoundButton.DisabledTextColor(UiTheme.MutedText, back);

            // Sağda değer + birim
            int unitW = UnitWidth(g);
            int x = Width - UiTheme.Space3;
            if (unitW > 0)
            {
                TextRenderer.DrawText(g, _unit, Font, new Rectangle(x - unitW, 0, unitW, Height), muted, TextFlags | TextFormatFlags.Right);
                x -= unitW + UiTheme.Space1;
            }
            string valueText = ValueText;
            int valueW = TextRenderer.MeasureText(g, valueText, Font, new Size(int.MaxValue, Height), TextFlags).Width;
            if (!IsEditing)
                TextRenderer.DrawText(g, valueText, Font, new Rectangle(x - valueW, 0, valueW, Height), text, TextFlags | TextFormatFlags.Right);
            int valueLeft = IsEditing ? _edit.Left : x - valueW;

            // Solda etiket (sığmazsa "…")
            int labelLeft = UiTheme.Space3;
            int labelW = Math.Max(0, valueLeft - UiTheme.Space2 - labelLeft);
            int fullW = TextRenderer.MeasureText(g, _label, Font, new Size(int.MaxValue, Height), TextFlags).Width;
            LabelTruncated = fullW > labelW;
            TextRenderer.DrawText(g, _label, Font, new Rectangle(labelLeft, 0, labelW, Height), text, TextFlags | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        /// <summary>İki satırlı görünüm: üstte ad (solda) ve değer (sağda), altta ince çizgi + topuz.</summary>
        private void PaintStacked(Graphics g)
        {
            Color parent = RoundRect.ParentBack(this);
            Color text = Enabled ? UiTheme.Text : RoundButton.DisabledTextColor(UiTheme.Text, parent);
            Color muted = Enabled ? UiTheme.MutedText : RoundButton.DisabledTextColor(UiTheme.MutedText, parent);
            int line = UiTheme.ScrubTopLine, valueW = ValueColumnWidth;

            // Değer kutu gibi görünmez; üstüne gelince ya da yazarken zemini belirir ("buraya yazılabilir")
            if (Enabled && (_hoverValue || IsEditing))
                RoundRect.Fill(g, new RectangleF(Width - valueW, 0, valueW, line), UiTheme.RadiusSmall, IsEditing ? UiTheme.Surface : UiTheme.SurfaceHover);
            if (IsEditing) RoundRect.Stroke(g, new RectangleF(Width - valueW, 0, valueW, line), UiTheme.RadiusSmall, UiTheme.Accent, UiTheme.InputBorderWidth);
            else
                TextRenderer.DrawText(g, _unit.Length > 0 ? ValueText + " " + _unit : ValueText, Font, new Rectangle(Width - valueW, 0, valueW, line),
                    _hoverValue || _dragging ? text : muted, TextFlags | TextFormatFlags.Right);

            int labelW = Math.Max(0, Width - valueW - _topReserve - UiTheme.Space1);
            LabelTruncated = TextRenderer.MeasureText(g, _label, Font, new Size(int.MaxValue, line), TextFlags).Width > labelW;
            TextRenderer.DrawText(g, _label, Font, new Rectangle(0, 0, labelW, line), text, TextFlags | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

            float h = UiTheme.SliderTrackHeight, y = TrackY, x = XOf(double.IsNaN(_preview) ? _value : _preview);
            Color track = Enabled ? UiTheme.Border : UiTheme.WithOpacity(UiTheme.Border, UiTheme.DisabledOpacity);
            RoundRect.Fill(g, new RectangleF(0, y - h / 2, Width, h), h / 2, track);
            if (!double.IsNaN(_mark))
                using (var brush = new SolidBrush(muted)) g.FillRectangle(brush, XOf(_mark) - 1, y - UiTheme.SliderThumbSize / 2f, 2, UiTheme.SliderThumbSize);
            float d = UiTheme.SliderThumbSize;
            var thumb = new RectangleF(x - d / 2, y - d / 2, d, d);
            Color ink = _dragging ? UiTheme.Accent : Enabled ? UiTheme.Text : UiTheme.Blend(UiTheme.MutedText, parent, 0.5);
            using (var brush = new SolidBrush(ink)) g.FillEllipse(brush, thumb);
            if (Focused && Enabled && ShowFocusCues && !IsEditing)
                using (var pen = new Pen(UiTheme.Accent, UiTheme.FocusRingWidth)) g.DrawEllipse(pen, thumb);
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); if (!Enabled) EndEdit(false); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_cursorHidden) { Cursor.Show(); _cursorHidden = false; }
                _tip.Dispose();
                _menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
